namespace API.Shared.Enums;

/// <summary>
/// Define los estados oficiales de una transacción de cobro asociada a una Cita.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de pago 100 % anticipado y reembolsos (90 % o 100 %) vía pasarela.
/// Reglas: Solo los pagos en estado Aprobado habilitan el pago confirmado y los reembolsos automáticos.
/// </remarks>
public enum EstadoPago
{
    Pendiente = 1,
    Aprobado = 2,
    Rechazado = 3,
    ReembolsadoParcial = 4,
    ReembolsadoTotal = 5,
    Cancelado = 6
}