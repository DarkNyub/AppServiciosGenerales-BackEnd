namespace API.Features.Usuarios;

/// <summary>
/// Persiste los tokens de dispositivos registrados por un usuario para recibir notificaciones push vía FCM.
/// </summary>
/// <remarks>
/// Flujo: Registro tras login/refresh y desactivación en logout desde App Cliente y App Prestador.
/// Reglas: TokenFcm es UNIQUE; si el dispositivo cambia de cuenta se reasigna al usuario activo para evitar fugas privadas.
/// </remarks>
public class DispositivoUsuario
{
    public int Id { get; set; }

    public int UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    /// <summary>Token único de registro emitido por Firebase Cloud Messaging para este dispositivo.</summary>
    public string TokenFcm { get; set; } = string.Empty;

    /// <summary>Plataforma origen normalizada (ANDROID, IOS o WEB).</summary>
    public string Plataforma { get; set; } = "ANDROID";

    public bool Activo { get; set; } = true;

    public DateTime FechaCreacionUtc { get; set; } = DateTime.UtcNow;
    public DateTime UltimaActualizacionUtc { get; set; } = DateTime.UtcNow;
}