using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Features.Citas;

/// <summary>
/// Expone los endpoints protegidos para cotizar, solicitar, consultar ofertas/bandejas, asignar atómicamente y operar Citas.
/// </summary>
/// <remarks>
/// Flujo: Operación completa de servicios entre App Cliente y App Prestador.
/// Reglas: Extrae siempre UsuarioId/Rol del JWT, blinda datos sensibles (Ley 1581) y evita doble asignación concurrente.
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

    private string ObtenerRolDelToken() =>
        User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;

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

    /// <summary>
    /// Crea una cita única o una serie recurrente (cita por cita) con respuestas de formulario.
    /// </summary>
    [Authorize(Roles = "Cliente")]
    [HttpPost("solicitar")]
    public async Task<IActionResult> SolicitarCita([FromBody] SolicitarCitaDto dto)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var citas = await _citaService.SolicitarCitaAsync(usuarioId, dto);
            var primera = citas[0];
            var mensaje = citas.Count == 1
                ? "Servicio solicitado"
                : $"Se programaron {citas.Count} servicios recurrentes (pago cita por cita).";

            return Ok(new RespuestaCitaDto(
                Mensaje: mensaje,
                CitaId: primera.Id,
                TotalPagar: primera.PrecioTotal,
                DesgloseJson: primera.PrecioServicio,
                GrupoRecurrenciaId: primera.GrupoRecurrenciaId,
                CitasCreadasIds: citas.Select(c => c.Id).ToList(),
                CantidadCitas: citas.Count
            ));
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

    /// <summary>
    /// Lista las ofertas pendientes dentro de la ciudad, actividades, movilidad y radio GPS del operador conectado.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpGet("disponibles")]
    public async Task<IActionResult> ObtenerCitasDisponibles()
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var ofertas = await _citaService.ObtenerCitasDisponiblesOperadorAsync(usuarioId);
            return Ok(ofertas);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Devuelve las Citas del Cliente autenticado o los servicios asignados al Operador autenticado.
    /// </summary>
    [Authorize(Roles = "Cliente,Operador")]
    [HttpGet("mis-citas")]
    public async Task<IActionResult> ObtenerMisCitas()
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var rol = ObtenerRolDelToken();
            var citas = await _citaService.ObtenerMisCitasAsync(usuarioId, rol);
            return Ok(citas);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Devuelve el estado y detalle operativo de una Cita validando titularidad (Anti-IDOR).
    /// </summary>
    [Authorize(Roles = "Cliente,Operador,Administrador")]
    [HttpGet("{id:int}")]
    public async Task<IActionResult> ObtenerDetalleCita(int id)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var rol = ObtenerRolDelToken();
            var detalle = await _citaService.ObtenerDetalleCitaAsync(id, usuarioId, rol);
            return Ok(detalle);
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
    /// Devuelve las respuestas del formulario de una Cita con aislamiento de mínimo privilegio (Ley 1581).
    /// </summary>
    [HttpGet("{id:int}/respuestas")]
    public async Task<IActionResult> ObtenerRespuestasCita(int id)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var rol = ObtenerRolDelToken();
            var respuestas = await _citaService.ObtenerRespuestasCitaAsync(id, usuarioId, rol);
            return Ok(respuestas);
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
    /// Cancela la cita indicada o todas las sesiones subsecuentes pendientes/asignadas del grupo recurrente.
    /// </summary>
    [Authorize(Roles = "Cliente")]
    [HttpPut("{id:int}/cancelar")]
    public async Task<IActionResult> CancelarCita(int id, [FromBody] CancelarCitaDto? dto = null)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var cancelarSubsecuentes = dto?.CancelarSubsecuentes ?? false;
            var canceladasIds = await _citaService.CancelarCitaClienteAsync(id, usuarioId, cancelarSubsecuentes);

            var mensaje = canceladasIds.Count == 1
                ? "Cita cancelada correctamente."
                : $"Se cancelaron {canceladasIds.Count} citas de la serie recurrente.";

            return Ok(new RespuestaCancelacionDto(mensaje, canceladasIds, canceladasIds.Count));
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
    /// Asigna atómicamente una Cita pendiente al operador autenticado validando KYC, disponibilidad, actividad y movilidad.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpPut("{id:int}/asignar")]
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

    /// <summary>
    /// Marca la Cita asignada como EnCamino cuando el operador sale hacia la ubicación del servicio.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpPut("{id:int}/en-camino")]
    public async Task<IActionResult> MarcarEnCamino(int id)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            await _citaService.MarcarEnCaminoAsync(id, usuarioId);
            return Ok(new RespuestaCitaDto("Estado actualizado: operador en camino."));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { Mensaje = ex.Message });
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

    /// <summary>
    /// Marca la Cita como finalizada únicamente si la solicita el operador asignado en estado operativo válido.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpPut("{id:int}/finalizar")]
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
            return StatusCode(StatusCodes.Status403Forbidden, new { Mensaje = ex.Message });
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
}