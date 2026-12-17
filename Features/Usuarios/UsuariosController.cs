using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Features.Usuarios;

/// <summary>
/// Expone el registro público de usuarios y los endpoints protegidos de estado operativo y verificación KYC.
/// </summary>
/// <remarks>
/// Flujo: Alta de usuarios, gestión de disponibilidad/GPS en App Prestador y aprobación KYC administrativa.
/// Reglas: Extrae siempre UsuarioId del JWT, protege verificación bajo rol Administrador y delega errores inesperados al middleware global.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class UsuariosController : ControllerBase
{
    private readonly UsuarioService _usuarioService;

    public UsuariosController(UsuarioService usuarioService)
    {
        _usuarioService = usuarioService;
    }

    private int ObtenerUsuarioIdDelToken() =>
        int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpPost("registro-cliente")]
    public async Task<IActionResult> RegistrarCliente([FromBody] RegistroClienteDto dto)
    {
        try
        {
            var result = await _usuarioService.RegistrarClienteAsync(dto);
            return Ok(new RespuestaUsuarioDto("Cliente registrado con éxito", result.Token, result.UsuarioId, result.ClienteId));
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

    [HttpPost("registro-operador")]
    public async Task<IActionResult> RegistrarOperador([FromBody] RegistroOperadorDto dto)
    {
        try
        {
            var result = await _usuarioService.RegistrarOperadorAsync(dto);
            return Ok(new RespuestaUsuarioDto(
                "Operador registrado con éxito. Tu cuenta quedó pendiente de validación KYC y bancaria.",
                result.Token,
                result.UsuarioId,
                result.OperadorId));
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
    /// Retorna el perfil operativo, checks KYC y zona GPS del operador autenticado.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpGet("operador/perfil")]
    public async Task<IActionResult> ObtenerPerfilOperador()
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var perfil = await _usuarioService.ObtenerPerfilOperadorAsync(usuarioId);
            return Ok(perfil);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Actualiza disponibilidad, coordenadas GPS y radio de cobertura del operador autenticado.
    /// </summary>
    [Authorize(Roles = "Operador")]
    [HttpPut("operador/estado")]
    public async Task<IActionResult> ActualizarEstadoOperador([FromBody] ActualizarEstadoOperadorDto dto)
    {
        try
        {
            var usuarioId = ObtenerUsuarioIdDelToken();
            var respuesta = await _usuarioService.ActualizarEstadoOperadorAsync(usuarioId, dto);
            return Ok(respuesta);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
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
    /// Actualiza los checks de validación KYC y cuenta bancaria de un operador (uso exclusivo de Administrador).
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPut("operadores/{operadorId:int}/verificacion")]
    public async Task<IActionResult> ActualizarVerificacionOperador(
        int operadorId,
        [FromBody] ActualizarVerificacionOperadorDto dto)
    {
        var actualizado = await _usuarioService.ActualizarVerificacionOperadorAsync(operadorId, dto);
        if (!actualizado)
            return NotFound(new { Mensaje = "Operador no encontrado." });

        return Ok(new { Mensaje = "Estado de verificación KYC/bancaria actualizado correctamente." });
    }
}