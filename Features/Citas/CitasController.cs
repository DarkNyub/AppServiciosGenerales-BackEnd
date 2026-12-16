using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Features.Citas;

/// <summary>
/// Expone los endpoints protegidos para solicitar, asignar y finalizar Citas.
/// </summary>
/// <remarks>
/// Flujo: Operación principal de servicios entre App Cliente y App Prestador.
/// Reglas: Extrae siempre el UsuarioId desde el JWT y retorna el desglose financiero calculado por servidor.
/// </remarks>
[Authorize]
[ApiController]
[Route("api/[controller]")]
public class CitasController : ControllerBase
{
    private readonly CitaService _citaService;

    public CitasController(CitaService citaService)
    {
        _citaService = citaService;
    }

    private int ObtenerUsuarioIdDelToken() =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    
    /// <summary>
    /// Devuelve la cotización oficial desglosada desde PostgreSQL para la actividad y ciudad indicadas.
    /// </summary>
    [HttpPost("cotizar")]
    public async Task<IActionResult> CotizarCita([FromBody] CotizarCitaDto dto)
    {
        try
        {
            var cotizacion = await _citaService.CotizarCitaAsync(dto);
            return Ok(cotizacion);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
    }

    [Authorize(Roles = "Cliente")]
    [HttpPost("solicitar")]
    public async Task<IActionResult> SolicitarCita([FromBody] SolicitarCitaDto dto)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var cita = await _citaService.SolicitarCitaAsync(usuarioId, dto);
            return Ok(new RespuestaCitaDto("Servicio solicitado", cita.Id, cita.PrecioTotal, cita.PrecioServicio));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
    }

    [Authorize(Roles = "Operador")]
    [HttpPut("{id}/asignar")]
    public async Task<IActionResult> AsignarOperador(int id)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            await _citaService.AsignarOperadorAsync(id, usuarioId);
            return Ok(new RespuestaCitaDto("Operador asignado con éxito"));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Mensaje = ex.Message });
        }
    }

    [Authorize(Roles = "Operador")]
    [HttpPut("{id}/finalizar")]
    public async Task<IActionResult> FinalizarCita(int id)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            await _citaService.FinalizarCitaAsync(id, usuarioId);
            return Ok(new RespuestaCitaDto("Servicio finalizado exitosamente. Listo para auditoría y cobro."));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
    }
}