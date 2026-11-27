using System.ComponentModel.DataAnnotations.Schema;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Citas;

public class Cita
{
    public int Id { get; set; }

    public int ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;

    public int? OperadorId { get; set; }
    public Operador? Operador { get; set; }

    public int ActividadId { get; set; }
    public Actividad Actividad { get; set; } = null!;

    // Enlace opcional al medio de pago seleccionado por el cliente
    public int? MedioPagoId { get; set; }
    public MedioPago? MedioPago { get; set; }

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

    // --- DESGLOSE FINANCIERO Y AUDITORÍA ---
    /// <summary>
    /// Almacena el desglose completo en formato JSON (tarifa base, recargos nocturnos, express, etc.).
    /// </summary>
    [Column(TypeName = "jsonb")]
    public string PrecioServicio { get; set; } = "{}";

    /// <summary>
    /// Abono fijo o calculado para el transporte del operador (COP).
    /// </summary>
    public int RecargoTransporte { get; set; }

    /// <summary>
    /// Total final a cobrar (COP). Persistido para agilizar reportes y cierres de caja.
    /// </summary>
    public int PrecioTotal { get; set; }
}