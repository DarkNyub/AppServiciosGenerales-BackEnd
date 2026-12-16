namespace API.Features.Citas;

/// <summary>
/// DTO recibido desde la App Cliente al solicitar un servicio (sin montos ni tarifas).
/// </summary>
/// <remarks>
/// Flujo: Solicitud inicial de Cita.
/// Reglas: Toda tarifa y recargo se calcula exclusivamente en el Backend (.NET 10) según ciudad y actividad.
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
    int? CiudadId = null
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

public record RespuestaCitaDto(
    string Mensaje,
    int? CitaId = null,
    int? TotalPagar = null,
    string? DesgloseJson = null
);