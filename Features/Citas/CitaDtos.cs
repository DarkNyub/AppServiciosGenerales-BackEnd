namespace API.Features.Citas;

/// <summary>
/// DTO recibido desde la App Cliente al solicitar un servicio.
/// </summary>
public record SolicitarCitaDto(
    int ActividadId,
    DateTime FechaProgramada,
    string DireccionServicio,
    double LatitudServicio,
    double LongitudServicio,
    double LatitudSolicitud,
    double LongitudSolicitud,
    string? PrecioServicio = null, // JSON serializado con el desglose de auditoría
    int? MedioPagoId = null        // ID del medio de pago seleccionado
);

/// <summary>
/// Estructura estándar para construir o validar el JSON de auditoría de precios.
/// </summary>
public record DesglosePrecioDto(
    int PrecioServicio,
    int RecargoTransporte,
    List<RecargoAdicionalDto> RecargosAdicionales,
    int Total
);

public record RecargoAdicionalDto(string Concepto, int Valor);

public record RespuestaCitaDto(
    string Mensaje,
    int? CitaId = null,
    int? TotalPagar = null,
    string? DesgloseJson = null
);