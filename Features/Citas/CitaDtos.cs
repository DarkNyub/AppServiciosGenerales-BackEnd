using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Respuesta enviada por el usuario para un campo configurable de la Actividad.
/// </summary>
public record RespuestaCampoInputDto(
    int CampoActividadId,
    string Valor
);

/// <summary>
/// DTO recibido desde la App Cliente al solicitar uno o varios servicios recurrentes (sin montos).
/// </summary>
/// <remarks>
/// Flujo: Solicitud única o recurrente (máx. 14 días, cita por cita).
/// Reglas: Calcula tarifas 100 % en servidor, valida campos dinámicos y exige aceptación Ley 1581 si hay datos sensibles.
/// </remarks>
public record SolicitarCitaDto(
    int ActividadId,
    DateTime FechaProgramada,
    string DireccionServicio,
    double LatitudServicio,
    double LongitudServicio,
    double LatitudSolicitud,
    double LongitudSolicitud,
    int? MedioPagoId = null,
    int? CiudadId = null,
    List<RespuestaCampoInputDto>? RespuestasCampos = null,
    bool AceptaTratamientoDatosSensibles = false,
    List<DateTime>? FechasAdicionales = null
);

/// <summary>
/// DTO de entrada para consultar la cotización oficial antes de confirmar la solicitud.
/// </summary>
public record CotizarCitaDto(
    int ActividadId,
    DateTime FechaProgramada,
    int? CiudadId = null
);

/// <summary>
/// Ítem individual dentro del desglose JSONB de una Cita (montos enteros en COP).
/// </summary>
public record ItemTarifaDto(string Codigo, string Concepto, int Valor);

/// <summary>
/// Estructura oficial persistida en Citas.PrecioServicio (jsonb) con cuadre exacto contra PrecioTotal.
/// </summary>
public record DesglosePrecioDto(
    string Moneda,
    List<ItemTarifaDto> Items,
    int Total
);

/// <summary>
/// Respuesta oficial de cotización devuelta por POST /api/Citas/cotizar.
/// </summary>
public record CotizacionCitaDto(
    int ActividadId,
    int CiudadId,
    string CiudadNombre,
    string Moneda,
    List<ItemTarifaDto> Items,
    int PrecioTotal,
    string DesgloseJson
);

/// <summary>
/// Respuesta de lectura aislada de un campo diligenciado en una Cita (Ley 1581).
/// </summary>
public record CitaRespuestaCampoDto(
    int CampoActividadId,
    EtapaFormulario Etapa,
    string Clave,
    string Etiqueta,
    string TipoDato,
    string Valor,
    bool EsDatoSensible,
    DateTime FechaRegistroUtc
);

/// <summary>
/// Entrada para cancelar una cita puntual o las sesiones subsecuentes de su grupo recurrente.
/// </summary>
public record CancelarCitaDto(
    bool CancelarSubsecuentes = false
);

/// <summary>
/// Resultado de cancelación puntual o recurrente de Citas.
/// </summary>
public record RespuestaCancelacionDto(
    string Mensaje,
    List<int> CitasCanceladasIds,
    int CantidadCanceladas
);

public record RespuestaCitaDto(
    string Mensaje,
    int? CitaId = null,
    int? TotalPagar = null,
    string? DesgloseJson = null,
    Guid? GrupoRecurrenciaId = null,
    List<int>? CitasCreadasIds = null,
    int? CantidadCitas = null
);