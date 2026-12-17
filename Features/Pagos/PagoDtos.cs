namespace API.Features.Pagos;

/// <summary>
/// Respuesta al generar o recuperar un enlace oficial de Checkout Pro en MercadoPago para una Cita.
/// </summary>
/// <remarks>
/// Flujo: Cobro del 100 % anticipado desde App Cliente.
/// Reglas: El monto proviene exclusivamente de Cita.PrecioTotal en BD y la preferencia es idempotente.
/// </remarks>
public record RespuestaCheckoutDto(
    int PagoId,
    int CitaId,
    string Proveedor,
    string Estado,
    int Monto,
    string Moneda,
    string? PreferenciaId,
    string? UrlCheckout,
    bool YaPagado,
    string Mensaje
);

/// <summary>
/// Estado financiero de los pagos asociados a una Cita específica (Anti-IDOR).
/// </summary>
public record EstadoPagoCitaDto(
    int CitaId,
    bool PagoConfirmado,
    DateTime? FechaPagoConfirmadoUtc,
    int MontoServicio,
    int? PagoId,
    string? Proveedor,
    string? EstadoPago,
    string? ReferenciaExterna,
    int MontoReembolsado,
    DateTime? FechaReembolsoUtc
);

/// <summary>
/// Entrada para solicitar reembolso administrativo o forzar reconciliación de reembolso en una Cita cancelada.
/// </summary>
public record ReembolsarPagoDto(
    int? MontoReembolso = null,
    string? Motivo = null
);

/// <summary>
/// Resultado de un reembolso procesado contra la pasarela externa.
/// </summary>
public record RespuestaReembolsoDto(
    string Mensaje,
    int CitaId,
    int MontoReembolsado,
    string EstadoPago,
    string? ReferenciaReembolsoExterna
);

/// <summary>
/// Detalle de un asiento individual dentro del ledger inmutable de la cartera del operador.
/// </summary>
public record MovimientoCarteraDto(
    int Id,
    int? CitaId,
    string TipoMovimiento,
    int MontoBruto,
    int PorcentajeComisionAplicado,
    int ComisionPlataforma,
    int MontoNeto,
    string Moneda,
    string ReferenciaIdempotencia,
    string Descripcion,
    DateTime FechaRegistroUtc
);

/// <summary>
/// Resumen contable de la cartera digital del operador derivado 100 % del ledger ACID.
/// </summary>
/// <remarks>
/// Flujo: Consulta de saldo y movimientos desde App Prestador.
/// Reglas: SaldoDisponible se calcula en vivo como SUM(MontoNeto) en PostgreSQL.
/// </remarks>
public record CarteraOperadorDto(
    int OperadorId,
    string Moneda,
    int SaldoDisponible,
    int TotalGanadoHistorico,
    int TotalComisionesPlataforma,
    int CantidadServiciosLiquidados,
    string? MedioPagoNombre,
    string NumeroCuentaPago,
    List<MovimientoCarteraDto> Movimientos
);