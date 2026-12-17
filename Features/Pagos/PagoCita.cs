using System.ComponentModel.DataAnnotations.Schema;
using API.Features.Citas;
using API.Shared.Enums;

namespace API.Features.Pagos;

/// <summary>
/// Registra la intención de pago, confirmación de pasarela y eventual reembolso de una Cita.
/// </summary>
/// <remarks>
/// Flujo: Cobro 100 % anticipado con MercadoPago Checkout Pro, webhooks verificados y reembolsos.
/// Reglas: Garantiza idempotencia mediante IdempotencyKey y ReferenciaExterna únicos; montos enteros en COP y fechas UTC.
/// </remarks>
public class PagoCita
{
    public int Id { get; set; }

    public int CitaId { get; set; }
    public Cita Cita { get; set; } = null!;

    /// <summary>Código del proveedor de pago (ej: MERCADOPAGO) gobernado por catálogo.</summary>
    public string Proveedor { get; set; } = "MERCADOPAGO";

    public EstadoPago Estado { get; set; } = EstadoPago.Pendiente;

    /// <summary>Monto total cobrado en pesos colombianos (int COP), igual a Cita.PrecioTotal.</summary>
    public int Monto { get; set; }

    public string Moneda { get; set; } = "COP";

    /// <summary>Clave única de idempotencia generada por el servidor para evitar cobros duplicados.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;

    /// <summary>Identificador de la preferencia de Checkout Pro creada en MercadoPago.</summary>
    public string? PreferenciaId { get; set; }

    /// <summary>Identificador oficial del pago confirmado por la pasarela (único cuando existe).</summary>
    public string? ReferenciaExterna { get; set; }

    /// <summary>URL oficial de pago devuelta por la pasarela para abrir desde App Cliente.</summary>
    public string? UrlCheckout { get; set; }

    /// <summary>Monto total reembolsado al cliente en COP (90 % por ventana vencida o 100 % por cancelación previa).</summary>
    public int MontoReembolsado { get; set; } = 0;

    /// <summary>Identificador del reembolso emitido por la pasarela externa.</summary>
    public string? ReferenciaReembolsoExterna { get; set; }

    /// <summary>Snapshot JSONB no sensible de respuesta/auditoría de la pasarela.</summary>
    [Column(TypeName = "jsonb")]
    public string? PayloadAuditoriaJson { get; set; }

    public DateTime FechaCreacionUtc { get; set; } = DateTime.UtcNow;
    public DateTime? FechaConfirmacionUtc { get; set; }
    public DateTime? FechaReembolsoUtc { get; set; }
}