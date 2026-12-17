using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace API.Features.Usuarios;

/// <summary>
/// Envía notificaciones push mediante Firebase Cloud Messaging (HTTP v1) a los dispositivos activos de uno o varios usuarios.
/// </summary>
/// <remarks>
/// Flujo: Alertas en tiempo real de nueva oferta, asignación, llegada UTC y cierre de Citas.
/// Reglas: Lee Firebase:ServiceAccountJson desde configuración (fuera de Git), nunca incluye datos sensibles Ley 1581 y no bloquea en develop sin credencial.
/// </remarks>
public class NotificacionFcmService
{
    private const string FcmScope = "https://www.googleapis.com/auth/firebase.messaging";
    private const string DefaultTokenUri = "https://oauth2.googleapis.com/token";

    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? _cachedAccessToken;
    private static DateTime _cachedTokenExpiresUtc = DateTime.MinValue;

    private readonly UsuarioRepository _usuarioRepository;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<NotificacionFcmService> _logger;

    public NotificacionFcmService(
        UsuarioRepository usuarioRepository,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<NotificacionFcmService> logger)
    {
        _usuarioRepository = usuarioRepository;
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }

    /// <summary>
    /// Despacha una notificación push segura a todos los dispositivos FCM activos de los usuarios indicados.
    /// </summary>
    public async Task EnviarNotificacionAUsuariosAsync(
        IEnumerable<int> usuarioIds,
        string titulo,
        string cuerpo,
        Dictionary<string, string>? datos = null)
    {
        var serviceAccountJson = _configuration["Firebase:ServiceAccountJson"];
        if (string.IsNullOrWhiteSpace(serviceAccountJson))
            return;

        try
        {
            var tokens = await _usuarioRepository.ObtenerTokensFcmActivosPorUsuariosIdsAsync(usuarioIds);
            if (tokens.Count == 0)
                return;

            var (projectId, accessToken) = await ObtenerCredencialOAuthAsync(serviceAccountJson);
            if (string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(accessToken))
                return;

            var client = _httpClientFactory.CreateClient("FirebaseFcm");
            var endpoint = $"https://fcm.googleapis.com/v1/projects/{Uri.EscapeDataString(projectId)}/messages:send";

            foreach (var token in tokens)
            {
                await EnviarMensajeIndividualAsync(client, endpoint, accessToken, token, titulo, cuerpo, datos);
            }
        }
        catch (Exception ex)
        {
            // Fallos de red o credencial externa nunca deben revertir la operación principal de una Cita
            _logger.LogWarning(ex, "No se pudo completar el despacho push FCM.");
        }
    }

    private async Task EnviarMensajeIndividualAsync(
        HttpClient client,
        string endpoint,
        string accessToken,
        string tokenFcm,
        string titulo,
        string cuerpo,
        Dictionary<string, string>? datos)
    {
        var payload = new
        {
            message = new
            {
                token = tokenFcm,
                notification = new
                {
                    title = titulo,
                    body = cuerpo
                },
                data = datos ?? []
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("FCM rechazó un envío push con HTTP {StatusCode}.", (int)response.StatusCode);
        }
    }

    private async Task<(string? ProjectId, string? AccessToken)> ObtenerCredencialOAuthAsync(string serviceAccountJson)
    {
        using var doc = JsonDocument.Parse(serviceAccountJson);
        var root = doc.RootElement;

        string? projectId = root.TryGetProperty("project_id", out var pProp) ? pProp.GetString() : null;
        string? clientEmail = root.TryGetProperty("client_email", out var eProp) ? eProp.GetString() : null;
        string? privateKey = root.TryGetProperty("private_key", out var kProp) ? kProp.GetString() : null;
        string tokenUri = root.TryGetProperty("token_uri", out var tProp) && !string.IsNullOrWhiteSpace(tProp.GetString())
            ? tProp.GetString()!
            : DefaultTokenUri;

        if (string.IsNullOrWhiteSpace(projectId) ||
            string.IsNullOrWhiteSpace(clientEmail) ||
            string.IsNullOrWhiteSpace(privateKey))
        {
            return (null, null);
        }

        if (!string.IsNullOrWhiteSpace(_cachedAccessToken) && DateTime.UtcNow < _cachedTokenExpiresUtc)
            return (projectId, _cachedAccessToken);

        await TokenLock.WaitAsync();
        try
        {
            if (!string.IsNullOrWhiteSpace(_cachedAccessToken) && DateTime.UtcNow < _cachedTokenExpiresUtc)
                return (projectId, _cachedAccessToken);

            var ahoraUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var headerJson = JsonSerializer.Serialize(new { alg = "RS256", typ = "JWT" });
            var claimsJson = JsonSerializer.Serialize(new
            {
                iss = clientEmail,
                scope = FcmScope,
                aud = tokenUri,
                iat = ahoraUnix,
                exp = ahoraUnix + 3600
            });

            string signingInput = $"{Base64UrlEncode(Encoding.UTF8.GetBytes(headerJson))}.{Base64UrlEncode(Encoding.UTF8.GetBytes(claimsJson))}";

            using var rsa = RSA.Create();
            rsa.ImportFromPem(privateKey.Replace("\\n", "\n").AsSpan());
            byte[] signature = rsa.SignData(
                Encoding.UTF8.GetBytes(signingInput),
                HashAlgorithmName.SHA256,
                RSASignaturePadding.Pkcs1
            );

            string assertion = $"{signingInput}.{Base64UrlEncode(signature)}";

            var client = _httpClientFactory.CreateClient("FirebaseFcm");
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, tokenUri)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                    ["assertion"] = assertion
                })
            };

            using var tokenResponse = await client.SendAsync(tokenRequest);
            if (!tokenResponse.IsSuccessStatusCode)
            {
                _logger.LogWarning("Error obteniendo token OAuth2 para FCM (HTTP {StatusCode}).", (int)tokenResponse.StatusCode);
                return (projectId, null);
            }

            var tokenBody = await tokenResponse.Content.ReadAsStringAsync();
            using var tokenDoc = JsonDocument.Parse(tokenBody);
            string? token = tokenDoc.RootElement.TryGetProperty("access_token", out var atProp)
                ? atProp.GetString()
                : null;
            int expiresIn = tokenDoc.RootElement.TryGetProperty("expires_in", out var expProp) && expProp.TryGetInt32(out var secs)
                ? secs
                : 3600;

            if (!string.IsNullOrWhiteSpace(token))
            {
                _cachedAccessToken = token;
                _cachedTokenExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn - 300));
            }

            return (projectId, token);
        }
        finally
        {
            TokenLock.Release();
        }
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}