using API.Shared.Security;

namespace API.Features.Autenticacion;

/// <summary>
/// Valida credenciales BCrypt y emite tokens JWT firmados para sesiones activas.
/// </summary>
/// <remarks>
/// Flujo: Autenticación y renovación de sesión.
/// Reglas: Normaliza correos y responde mensaje genérico ante fallos de login para evitar enumeración de cuentas.
/// </remarks>
public class AutenticacionService
{
    private readonly AutenticacionRepository _repository;
    private readonly PasswordHasher _passwordHasher;
    private readonly JwtTokenService _jwtService;

    public AutenticacionService(AutenticacionRepository repository, PasswordHasher passwordHasher, JwtTokenService jwtService)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
    }

    public async Task<RespuestaLoginDto> LoginAsync(LoginDto dto)
    {
        var usuario = await _repository.ObtenerUsuarioPorEmailAsync(dto.Email);

        if (usuario == null || !usuario.Activo || !_passwordHasher.VerifyPassword(dto.Password, usuario.PasswordHash))
            throw new UnauthorizedAccessException("Credenciales inválidas.");

        var token = _jwtService.GenerarToken(usuario);

        return new RespuestaLoginDto(
            Token: token,
            RolId: (int)usuario.Rol,
            Rol: usuario.Rol.ToString(),
            UsuarioId: usuario.Id,
            NombreCompleto: usuario.NombreCompleto,
            Email: usuario.Email
        );
    }

    public async Task<RespuestaLoginDto> RefreshTokenAsync(int usuarioId)
    {
        var usuario = await _repository.ObtenerUsuarioPorIdAsync(usuarioId);

        if (usuario == null || !usuario.Activo)
            throw new UnauthorizedAccessException("Usuario no encontrado o inactivo.");

        var token = _jwtService.GenerarToken(usuario);

        return new RespuestaLoginDto(
            Token: token,
            RolId: (int)usuario.Rol,
            Rol: usuario.Rol.ToString(),
            UsuarioId: usuario.Id,
            NombreCompleto: usuario.NombreCompleto,
            Email: usuario.Email
        );
    }

    public async Task ReiniciarPasswordAsync(ReiniciarPasswordDto dto)
    {
        var usuario = await _repository.ObtenerUsuarioPorEmailAsync(dto.Email);
        if (usuario == null)
            throw new KeyNotFoundException("Usuario no encontrado.");

        usuario.PasswordHash = _passwordHasher.HashPassword(dto.NuevaPassword);
        await _repository.ActualizarUsuarioAsync(usuario);
    }

    public string GenerarHashManual(string passwordClara) =>
        _passwordHasher.HashPassword(passwordClara);
}