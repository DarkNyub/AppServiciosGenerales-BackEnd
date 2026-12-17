using API.Features.Citas;
using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Pagos;

/// <summary>
/// Asiento contable inmutable (ledger ACID) en la cartera digital de un Operador.
/// </summary>
/// <remarks>
/// Flujo: Abono neto idempotente al finalizar una Cita y futuras dispersiones bancarias.
/// Reglas: ReferenciaIdempotencia única impide abonos duplicados; conserva snapshot del porcentaje de comisión aplicado.
/// </remarks>
public class MovimientoCartera
{
    public int Id { get; set; }

    public int OperadorId { get; set; }
    public Operador Operador { get; set; } = null!;

    /// <summary>Cita origen del abono (nulo únicamente en dispersiones o ajustes administrativos).</summary>
    public int? CitaId { get; set; }
    public Cita? Cita { get; set; }

    public TipoMovimientoCartera TipoMovimiento { get; set; }

    /// <summary>Valor bruto del servicio en COP antes de descontar comisión de plataforma.</summary>
    public int MontoBruto { get; set; }

    /// <summary>Snapshot del parámetro PORCENTAJE_COMISION_PLATAFORMA vigente al momento del asiento.</summary>
    public int PorcentajeComisionAplicado { get; set; }

    /// <summary>Comisión retenida por la plataforma en COP.</summary>
    public int ComisionPlataforma { get; set; }

    /// <summary>Monto neto con signo en COP (+ abono al operador, - retiro/dispersión).</summary>
    public int MontoNeto { get; set; }

    public string Moneda { get; set; } = "COP";

    /// <summary>Clave única de idempotencia contable (ej: ABONO-CITA-123) para impedir doble abono.</summary>
    public string ReferenciaIdempotencia { get; set; } = string.Empty;

    public string Descripcion { get; set; } = string.Empty;

    public DateTime FechaRegistroUtc { get; set; } = DateTime.UtcNow;
}