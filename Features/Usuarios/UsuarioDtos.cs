namespace API.Features.Usuarios;

/// <summary>
/// Datos de entrada para registrar un nuevo cliente en la plataforma.
/// </summary>
public record RegistroClienteDto(
    string NombreCompleto,
    string Email,
    string Password,
    string Telefono,
    string DireccionPrincipal
);

/// <summary>
/// Datos de entrada para registrar un prestador con múltiples actividades y datos bancarios de dispersión.
/// </summary>
/// <remarks>
/// Flujo: Registro desde App Prestador.
/// Reglas: Recibe al menos una Actividad activa, MedioPagoId y NumeroCuentaPago; inicia sin KYC aprobado.
/// </remarks>
public record RegistroOperadorDto(
    string NombreCompleto,
    string Email,
    string Password,
    string Telefono,
    int MedioTransporteId,
    List<int> ActividadIds,
    int MedioPagoId,
    string NumeroCuentaPago,
    int? CiudadId = null
);

public record RespuestaUsuarioDto(
    string Mensaje,
    string Token,
    int UsuarioId,
    int PerfilId
);