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
/// Flujo: Solicitud única o recurrente (máx. días parametrizado en BD, cita por cita).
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
/// Oferta de servicio visible para operadores elegibles antes de aceptar (sin dirección exacta ni datos Ley 1581).
/// </summary>
/// <remarks>
/// Flujo: Bandeja "Ofertas disponibles" en App Prestador.
/// Reglas: Aplica mínimo privilegio exponiendo solo ciudad, distancia aproximada, horario, actividad y valor oficial.
/// </remarks>
public record CitaDisponibleDto(
    int CitaId,
    int ActividadId,
    string ActividadNombre,
    bool RequiereEquipo,
    string CiudadNombre,
    DateTime FechaProgramadaUtc,
    double DistanciaKm,
    int PrecioTotal,
    string Moneda,
    bool EsRecurrente
);

/// <summary>
/// Resumen operativo completo de una Cita para bandejas, seguimiento en vivo, pago y ventana de confirmación UTC.
/// </summary>
/// <remarks>
/// Flujo: GET /api/Citas/mis-citas y GET /api/Citas/{id}.
/// Reglas: Solo se entrega a titulares autorizados, expone fechas UTC del servidor y nunca mezcla respuestas sensibles Ley 1581.
/// </remarks>
public record CitaResumenDto(
    int CitaId,
    int EstadoId,
    string Estado,
    int ActividadId,
    string ActividadNombre,
    string CiudadNombre,
    DateTime FechaSolicitudUtc,
    DateTime FechaProgramadaUtc,
    string DireccionServicio,
    double LatitudServicio,
    double LongitudServicio,
    int PrecioTotal,
    string DesgloseJson,
    string? MedioPagoNombre,
    Guid? GrupoRecurrenciaId,
    int? IndiceRecurrencia,
    int? OperadorId,
    string? OperadorNombre,
    string? OperadorTelefono,
    string? ClienteNombre,
    string? ClienteTelefono,
    DateTime? FechaLlegadaOperadorUtc,
    DateTime? FechaLimiteConfirmacionUtc,
    DateTime? FechaConfirmacionClienteUtc,
    DateTime? FechaFinalizacionUtc,
    bool TieneDiscrepanciaHorario,
    string? MotivoCancelacion,
    int MontoPenalizacion,
    int MontoReembolso,
    bool YaCalificadaPorUsuario,
    bool PagoConfirmado,
    DateTime? FechaPagoConfirmadoUtc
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

/// <summary>
/// Respuesta al reportar llegada del prestador con la ventana límite UTC calculada en servidor.
/// </summary>
public record RespuestaLlegadaDto(
    string Mensaje,
    int CitaId,
    DateTime FechaLlegadaOperadorUtc,
    DateTime FechaLimiteConfirmacionUtc,
    int VentanaConfirmacionMinutos
);

/// <summary>
/// Entrada opcional para enviar las respuestas del formulario dinámico etapa Cierre al finalizar la Cita.
/// </summary>
public record FinalizarCitaDto(
    List<RespuestaCampoInputDto>? RespuestasCampos = null
);

/// <summary>
/// Entrada para emitir la calificación bidireccional (Cliente <-> Operador) tras finalizar una Cita.
/// </summary>
public record CalificarCitaDto(
    int Puntaje,
    string? Comentario = null
);

/// <summary>
/// Confirmación de registro de calificación bidireccional.
/// </summary>
public record RespuestaCalificacionDto(
    string Mensaje,
    int CalificacionId,
    int CitaId,
    int Puntaje,
    DateTime FechaCreacionUtc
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