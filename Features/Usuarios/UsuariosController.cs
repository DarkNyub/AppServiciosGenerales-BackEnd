using Microsoft.AspNetCore.Mvc;

namespace API.Features.Usuarios;

/// <summary>
/// Expone los endpoints públicos de registro para Clientes y Operadores.
/// </summary>
/// <remarks>
/// Flujo: Alta de usuarios en App Cliente y App Prestador.
/// Reglas: Mapea validaciones de dominio a 400/409 y delega fallos inesperados al middleware global.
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
}