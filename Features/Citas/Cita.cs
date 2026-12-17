using System.ComponentModel.DataAnnotations.Schema;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Entidad transaccional central que representa un servicio solicitado (genérica multi-vertical OCP).
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida completo del servicio desde solicitud hasta llegada, cierre, penalización/reembolso y calificación.
/// Reglas: Desglose JSONB == PrecioTotal (COP), timestamps UTC de servidor, recurrencia cita por cita y trazabilidad Ley 1581.
/// </remarks>
public class Cita
{
    public int Id { get; set; }

    public int ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;

    public int? OperadorId { get; set; }
    public Operador? Operador { get; set; }

    public int ActividadId { get; set; }
    public Actividad Actividad { get; set; } = null!;

    public int? MedioPagoId { get; set; }
    public MedioPago? MedioPago { get; set; }

    public int? CiudadId { get; set; }
    public Ciudad? Ciudad { get; set; }

    public DateTime FechaSolicitud { get; set; } = DateTime.UtcNow;
    public DateTime FechaProgramada { get; set; }

    public EstadoCita Estado { get; set; } = EstadoCita.Pendiente;

    // --- LLEGADA, VENTANA DE CONFIRMACIÓN UTC Y AUDITORÍA OPERATIVA ---
    /// <summary>Timestamp UTC generado en servidor cuando el operador reporta llegada al destino.</summary>
    public DateTime? FechaLlegadaOperadorUtc { get; set; }

    /// <summary>Límite UTC calculado con VENTANA_CONFIRMACION_MINUTOS; permite evaluar vencimiento sin timers en memoria.</summary>
    public DateTime? FechaLimiteConfirmacionUtc { get; set; }

    /// <summary>Timestamp UTC en que el cliente confirmó la llegada del operador.</summary>
    public DateTime? FechaConfirmacionClienteUtc { get; set; }

    /// <summary>Timestamp UTC en que el operador cerró la prestación del servicio.</summary>
    public DateTime? FechaFinalizacionUtc { get; set; }

    /// <summary>Bandera automática para futura auditoría Backoffice cuando se detecta discrepancia o vencimiento de ventana.</summary>
    public bool TieneDiscrepanciaHorario { get; set; } = false;

    /// <summary>Código trazable de cancelación (ej: CANCELADA_CLIENTE, NO_CONFIRMACION_LLEGADA).</summary>
    public string? MotivoCancelacion { get; set; }

    /// <summary>Monto retenido en COP según PORCENTAJE_PENALIZACION_CANCELACION si vence la ventana de confirmación.</summary>
    public int MontoPenalizacion { get; set; } = 0;

    /// <summary>Saldo en COP pendiente o programado para reembolso vía pasarela (Fase 4).</summary>
    public int MontoReembolso { get; set; } = 0;

    // --- RECURRENCIA CITA POR CITA (MÁX. 2 SEMANAS) ---
    /// <summary>Identificador compartido entre citas independientes creadas en una misma solicitud recurrente.</summary>
    public Guid? GrupoRecurrenciaId { get; set; }

    /// <summary>Posición secuencial de esta sesión dentro del grupo recurrente (1, 2, 3...).</summary>
    public int? IndiceRecurrencia { get; set; }

    // --- TRAZABILIDAD LEY 1581 / HABEAS DATA ---
    /// <summary>Fecha UTC en que el cliente autorizó el tratamiento de datos sensibles al solicitar la cita.</summary>
    public DateTime? FechaAceptacionLey1581Utc { get; set; }

    // --- DATOS GEOGRÁFICOS DEL SERVICIO (DESTINO) ---
    public string DireccionServicio { get; set; } = string.Empty;
    public double LatitudServicio { get; set; }
    public double LongitudServicio { get; set; }

    // --- AUDITORÍA ANTIFRAUDE (ORIGEN) ---
    public double LatitudSolicitud { get; set; }
    public double LongitudSolicitud { get; set; }

    // --- DESGLOSE FINANCIERO Y AUDITORÍA (100 % SERVIDOR) ---
    /// <summary>
    /// Desglose variable en JSONB (tarifa base, movilidad/transporte, nocturno, festivo, insumos, etc.).
    /// </summary>
    [Column(TypeName = "jsonb")]
    public string PrecioServicio { get; set; } = "{}";

    /// <summary>
    /// Total final exacto a cobrar en pesos colombianos (COP). Debe cuadrar con la suma de PrecioServicio.
    /// </summary>
    public int PrecioTotal { get; set; }

    // --- RESPUESTAS DE FORMULARIOS DINÁMICOS Y FEEDBACK BIDIRECCIONAL ---
    public ICollection<CitaRespuestaCampo> RespuestasCampos { get; set; } = new List<CitaRespuestaCampo>();
    public ICollection<CitaCalificacion> Calificaciones { get; set; } = new List<CitaCalificacion>();
}