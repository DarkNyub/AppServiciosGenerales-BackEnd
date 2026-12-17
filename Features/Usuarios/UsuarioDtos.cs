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

/// <summary>
/// Actividad habilitada dentro del perfil de un operador.
/// </summary>
public record ActividadHabilitadaDto(
    int ActividadId,
    string Nombre
);

/// <summary>
/// Perfil operativo completo del prestador autenticado (estado KYC, disponibilidad, cobertura y actividades).
/// </summary>
/// <remarks>
/// Flujo: Carga principal del Home en App Prestador.
/// Reglas: Expone el estado real de los checks KYC/bancarios y la zona GPS activa desde el servidor.
/// </remarks>
public record PerfilOperadorDto(
    int OperadorId,
    int UsuarioId,
    string NombreCompleto,
    string Email,
    string Telefono,
    bool Disponible,
    bool KycIdentidadAprobado,
    bool KycAntecedentesAprobado,
    bool CuentaPagoValidada,
    bool PuedeOperar,
    int? CiudadId,
    string? CiudadNombre,
    int MedioTransporteId,
    string MedioTransporteNombre,
    int? MedioPagoId,
    string? MedioPagoNombre,
    string NumeroCuentaPago,
    int RadioCoberturaKm,
    double? LatitudActual,
    double? LongitudActual,
    DateTime? UltimaUbicacionUtc,
    List<ActividadHabilitadaDto> Actividades
);

/// <summary>
/// Solicitud de App Prestador para activar/desactivar disponibilidad y actualizar GPS o radio de cobertura.
/// </summary>
public record ActualizarEstadoOperadorDto(
    bool Disponible,
    double? Latitud = null,
    double? Longitud = null,
    int? RadioCoberturaKm = null
);

/// <summary>
/// Confirmación del estado operativo vigente del prestador tras actualizar disponibilidad o ubicación.
/// </summary>
public record RespuestaEstadoOperadorDto(
    string Mensaje,
    bool Disponible,
    int RadioCoberturaKm,
    double? LatitudActual,
    double? LongitudActual,
    DateTime? UltimaUbicacionUtc
);

/// <summary>
/// Entrada administrativa para actualizar los checks de validación KYC y bancaria de un operador.
/// </summary>
public record ActualizarVerificacionOperadorDto(
    bool KycIdentidadAprobado,
    bool KycAntecedentesAprobado,
    bool CuentaPagoValidada,
    string? KycProveedorReferencia = null
);

/// <summary>
/// Entrada para vincular o refrescar el token FCM del dispositivo del usuario autenticado.
/// </summary>
public record RegistrarDispositivoFcmDto(
    string TokenFcm,
    string Plataforma = "ANDROID"
);

/// <summary>
/// Entrada para desactivar un token FCM al cerrar sesión en el dispositivo.
/// </summary>
public record DesactivarDispositivoFcmDto(
    string TokenFcm
);

/// <summary>
/// Confirmación del estado de registro de un dispositivo FCM.
/// </summary>
public record RespuestaDispositivoFcmDto(
    string Mensaje,
    int DispositivoId,
    string Plataforma,
    bool Activo,
    DateTime UltimaActualizacionUtc
);