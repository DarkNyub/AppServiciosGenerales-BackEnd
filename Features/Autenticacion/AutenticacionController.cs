using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace API.Features.Autenticacion;

/// <summary>
/// Expone los endpoints de inicio de sesión, renovación JWT y utilidades administrativas de credenciales.
/// </summary>
/// <remarks>
/// Flujo: Autenticación transversal para App Cliente, App Prestador y Administración.
/// Reglas: Protege reinicio de contraseñas bajo rol Administrador y restringe util-generar-hash exclusivamente a Development.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class AutenticacionController : ControllerBase
{
    private readonly AutenticacionService _service;
    private readonly IHostEnvironment _environment;

    public AutenticacionController(AutenticacionService service, IHostEnvironment environment)
    {
        _service = service;
        _environment = environment;
    }

    [EnableRateLimiting("AuthStrict")]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto dto)
    {
        try
        {
            var respuesta = await _service.LoginAsync(dto);
            return Ok(respuesta);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
    }

    [Authorize]
    [HttpPost("refresh-token")]
    public async Task<IActionResult> RefreshToken()
    {
        try
        {
            var claimId = User.FindFirst(ClaimTypes.NameIdentifier) ?? User.FindFirst("id");
            if (claimId == null || !int.TryParse(claimId.Value, out int usuarioId))
                return Unauthorized(new { Mensaje = "Token inválido o sin información de usuario." });

            var respuesta = await _service.RefreshTokenAsync(usuarioId);
            return Ok(respuesta);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Reinicia la contraseña de un usuario registrado (uso exclusivo de Administrador hasta habilitar flujo OTP).
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPost("reiniciar-password")]
    public async Task<IActionResult> ReiniciarPassword([FromBody] ReiniciarPasswordDto dto)
    {
        try
        {
            await _service.ReiniciarPasswordAsync(dto);
            return Ok(new { Mensaje = "Contraseña actualizada exitosamente." });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Utilidad de apoyo para generar hashes BCrypt únicamente en entorno local Development.
    /// </summary>
    [HttpPost("util-generar-hash")]
    public IActionResult GenerarHash([FromBody] UtilGenerarHashDto dto)
    {
        // Bloqueo estricto fuera de Development para evitar abuso de CPU (DoS sobre BCrypt)
        if (!_environment.IsDevelopment())
            return NotFound();

        var hash = _service.GenerarHashManual(dto.PasswordClara);
        return Ok(new { PasswordOriginal = dto.PasswordClara, HashGenerado = hash });
    }
}