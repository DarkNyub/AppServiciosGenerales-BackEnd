namespace API.Shared.Enums;

/// <summary>
/// Clasifica cada asiento inmutable registrado en el libro mayor (ledger) de la cartera del prestador.
/// </summary>
/// <remarks>
/// Flujo: Abono neto al finalizar una Cita y futuras dispersiones o ajustes desde Backoffice.
/// Reglas: El saldo del operador siempre se deriva de la suma de asientos ACID, nunca de un saldo sobrescrito.
/// </remarks>
public enum TipoMovimientoCartera
{
    AbonoServicio = 1,
    RetiroDispersion = 2,
    AjusteCredito = 3,
    AjusteDebito = 4
}