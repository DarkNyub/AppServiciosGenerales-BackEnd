using System.Net;
using System.Text.Json;

namespace API.Shared.Middleware;

/// <summary>
/// Captura excepciones no controladas en todo el pipeline HTTP y responde en JSON uniforme.
/// </summary>
/// <remarks>
/// Flujo: Transversal a todos los endpoints del Backend Central.
/// Reglas: Registra el fallo completo en logs y oculta el detalle técnico fuera de Development.
/// </remarks>
public class GlobalExceptionHandlerMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionHandlerMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public GlobalExceptionHandlerMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionHandlerMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    /// <summary>
    /// Ejecuta el siguiente middleware y captura cualquier excepción no controlada.
    /// </summary>
    /// <param name="context">Contexto HTTP de la petición actual.</param>
    /// <returns>Tarea asíncrona del procesamiento de la petición.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ocurrió un error interno no controlado: {Message}", ex.Message);
            await HandleExceptionAsync(context, ex);
        }
    }

    private Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        context.Response.ContentType = "application/json";
        context.Response.StatusCode = (int)HttpStatusCode.InternalServerError;

        // Solo exponemos el detalle técnico en Development para no filtrar información interna en Producción
        var response = new
        {
            StatusCode = context.Response.StatusCode,
            Message = "Error interno del servidor. Revisa los logs para más detalles.",
            DetalleTecnico = _environment.IsDevelopment() ? exception.Message : null
        };

        var jsonResponse = JsonSerializer.Serialize(response);
        return context.Response.WriteAsync(jsonResponse);
    }
}