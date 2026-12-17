using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace API.Features.Pagos;

/// <summary>
/// Expone los endpoints de Checkout Pro (MercadoPago), webhooks verificados, reembolsos y cartera digital del operador.
/// </summary>
/// <remarks>
/// Flujo: Cobro 100 % anticipado en App Cliente, liquidación/cartera en App Prestador y notificaciones de pasarela.
/// Reglas: Extrae UsuarioId/Rol del JWT, valida firma HMAC en webhook y aplica aislamiento Anti-IDOR en consultas financieras.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class PagosController : ControllerBase
{
    private readonly PagoService _pagoService;

    public PagosController(PagoService pagoService)
    {
        _pagoService = pagoService;
    }

    private int ObtenerUsuarioIdDelToken() =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private string ObtenerRolDelToken() =>
        User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

    /// <summary>
    /// Crea o recupera un enlace oficial de Checkout Pro en MercadoPago por el 100 % del valor de la Cita.
    /// </summary>
    [Authorize(Roles = "Cliente")]
    [HttpPost("citas/{citaId:int}/checkout")]
    public async Task<IActionResult> CrearCheckout(int citaId)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var resultado = await _pagoService.CrearCheckoutCitaAsync(citaId, usuarioId);
            return Ok(resultado);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { Mensaje = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Consulta el estado de pago y eventual reembolso de una Cita validando titularidad (Anti-IDOR).
    /// </summary>
    [Authorize(Roles = "Cliente,Operador,Administrador")]
    [HttpGet("citas/{citaId:int}")]
    public async Task<IActionResult> ObtenerEstadoPago(int citaId)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var rol = ObtenerRolDelToken();
            var estado = await _pagoService.ObtenerEstadoPagoCitaAsync(citaId, usuarioId, rol);
            return Ok(estado);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Recibe notificaciones asíncronas de MercadoPago verificando firma HMAC-SHA256 y estado real contra la API externa.
    /// </summary>
    [EnableRateLimiting("Webhook")]
    [AllowAnonymous]
    [HttpPost("webhooks/mercadopago")]
    public async Task<IActionResult> RecibirWebhookMercadoPago([FromQuery(Name = "data.id")] string? dataId = null)
    {
        try
        {
            using var reader = new StreamReader(Request.Body);
            string rawBody = await reader.ReadToEndAsync();

            string? xSignature = Request.Headers["x-signature"].FirstOrDefault();
            string? xRequestId = Request.Headers["x-request-id"].FirstOrDefault();

            await _pagoService.ProcesarWebhookMercadoPagoAsync(dataId, xSignature, xRequestId, rawBody);
            return Ok(new { Mensaje = "Notificación procesada." });
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Emite o reconcilia un reembolso total o parcial contra MercadoPago (uso exclusivo de Administrador).
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPost("citas/{citaId:int}/reembolso")]
    public async Task<IActionResult> ReembolsarCita(int citaId, [FromBody] ReembolsarPagoDto dto)
    {
        try
        {
            var monto = dto.MontoReembolso ?? 0;
            if (monto <= 0)
                return BadRequest(new { Mensaje = "Debes especificar un monto de reembolso mayor a cero (COP)." });

            var resultado = await _pagoService.ProcesarReembolsoSiAplicaAsync(citaId, monto);
            if (resultado == null)
                return NotFound(new { Mensaje = "No se encontró un pago aprobado elegible para reembolso en esta cita." });

            return Ok(resultado);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Retorna el saldo disponible y el historial inmutable del ledger de cartera del operador autenticado.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpGet("cartera")]
    public async Task<IActionResult> ObtenerMiCartera()
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var cartera = await _pagoService.ObtenerCarteraOperadorAsync(usuarioId);
            return Ok(cartera);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
    }
}