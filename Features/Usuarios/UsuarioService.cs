using API.Shared.Enums;
using API.Shared.Security;

namespace API.Features.Usuarios;

/// <summary>
/// Gestiona el registro de clientes y operadores aplicando validaciones de negocio y seguridad.
/// </summary>
/// <remarks>
/// Flujo: Alta de usuarios y emisión inicial de JWT.
/// Reglas: Los operadores nacen con Disponible = false y checks KYC/bancario pendientes hasta aprobación externa.
/// </remarks>
public class UsuarioService
{
    private readonly UsuarioRepository _repository;
    private readonly PasswordHasher _passwordHasher;
    private readonly JwtTokenService _jwtService;

    public UsuarioService(UsuarioRepository repository, PasswordHasher passwordHasher, JwtTokenService jwtService)
    {
        _repository = repository;
        _passwordHasher = passwordHasher;
        _jwtService = jwtService;
    }

    /// <summary>
    /// Registra un nuevo cliente y devuelve su JWT inicial.
    /// </summary>
    public async Task<(string Token, int UsuarioId, int ClienteId)> RegistrarClienteAsync(RegistroClienteDto dto)
    {
        var emailNormalizado = dto.Email.Trim().ToLowerInvariant();
        if (await _repository.ExisteEmailAsync(emailNormalizado))
            throw new InvalidOperationException("Ya existe una cuenta registrada con este correo electrónico.");

        var usuario = new Usuario
        {
            NombreCompleto = dto.NombreCompleto.Trim(),
            Email = emailNormalizado,
            PasswordHash = _passwordHasher.HashPassword(dto.Password),
            Telefono = dto.Telefono.Trim(),
            Rol = RolUsuario.Cliente
        };

        var cliente = new Cliente
        {
            Usuario = usuario,
            DireccionPrincipal = dto.DireccionPrincipal.Trim()
        };

        await _repository.CrearClienteAsync(cliente);

        var token = _jwtService.GenerarToken(usuario);
        return (token, usuario.Id, cliente.Id);
    }

    /// <summary>
    /// Registra un nuevo operador vinculado a una o varias actividades activas y sus datos bancarios.
    /// </summary>
    /// <remarks>
    /// Flujo: Registro desde App Prestador.
    /// Reglas: Asigna Disponible = false y checks KYC/cuenta en false hasta verificación de terceros.
    /// </remarks>
    public async Task<(string Token, int UsuarioId, int OperadorId)> RegistrarOperadorAsync(RegistroOperadorDto dto)
    {
        var emailNormalizado = dto.Email.Trim().ToLowerInvariant();
        if (await _repository.ExisteEmailAsync(emailNormalizado))
            throw new InvalidOperationException("Ya existe una cuenta registrada con este correo electrónico.");

        if (dto.ActividadIds == null || dto.ActividadIds.Count == 0)
            throw new ArgumentException("Debes seleccionar al menos una actividad para operar.");

        if (string.IsNullOrWhiteSpace(dto.NumeroCuentaPago))
            throw new ArgumentException("Debes ingresar el número de cuenta o celular para recibir pagos.");

        if (!await _repository.ExisteMedioTransporteActivoAsync(dto.MedioTransporteId))
            throw new ArgumentException("El medio de transporte seleccionado no existe o está inactivo.");

        if (!await _repository.ExisteMedioPagoActivoAsync(dto.MedioPagoId))
            throw new ArgumentException("El medio de pago seleccionado no existe o está inactivo.");

        var idsUnicos = dto.ActividadIds.Distinct().ToList();
        var idsValidos = await _repository.ObtenerActividadIdsActivasAsync(idsUnicos);
        if (idsValidos.Count != idsUnicos.Count)
            throw new ArgumentException("Una o más actividades seleccionadas no existen o están inactivas.");

        var ahoraUtc = DateTime.UtcNow;

        var usuario = new Usuario
        {
            NombreCompleto = dto.NombreCompleto.Trim(),
            Email = emailNormalizado,
            PasswordHash = _passwordHasher.HashPassword(dto.Password),
            Telefono = dto.Telefono.Trim(),
            Rol = RolUsuario.Operador
        };
        
        int ciudadIdResuelto;
        if (dto.CiudadId.HasValue)
        {
            if (!await _repository.ExisteCiudadActivaAsync(dto.CiudadId.Value))
                throw new ArgumentException("La ciudad de operación seleccionada no existe o está inactiva.");
            ciudadIdResuelto = dto.CiudadId.Value;
        }
        else
        {
            var ciudadesActivas = await _repository.ObtenerCiudadIdsActivasAsync();
            if (ciudadesActivas.Count != 1)
                throw new ArgumentException("Debes seleccionar una ciudad de operación activa.");
            ciudadIdResuelto = ciudadesActivas[0];
        }

        var operador = new Operador
        {
            Usuario = usuario,
            MedioTransporteId = dto.MedioTransporteId,
            MedioPagoId = dto.MedioPagoId,
            CiudadId = ciudadIdResuelto,
            NumeroCuentaPago = dto.NumeroCuentaPago.Trim(),
            // Regla crítica: ningún operador inicia disponible ni con KYC aprobado
            Disponible = false,
            KycIdentidadAprobado = false,
            KycAntecedentesAprobado = false,
            CuentaPagoValidada = false,
            OperadorActividades = idsValidos.Select(actividadId => new OperadorActividad
            {
                ActividadId = actividadId,
                Activo = true,
                FechaAsignacionUtc = ahoraUtc
            }).ToList()
        };

        await _repository.CrearOperadorAsync(operador);

        var token = _jwtService.GenerarToken(usuario);
        return (token, usuario.Id, operador.Id);
    }
}