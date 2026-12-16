using System.ComponentModel.DataAnnotations.Schema;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Entidad transaccional central que representa un servicio solicitado (genérica multi-vertical OCP).
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida completo del servicio desde solicitud hasta cierre y liquidación.
/// Reglas: Todos los recargos viven en PrecioServicio (jsonb) y su suma cuadra exactamente con PrecioTotal (int COP).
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
}