using API.Features.Catalogos;

namespace API.Features.Citas;

/// <summary>
/// Persiste la respuesta diligenciada para un campo configurable dentro de una Cita específica.
/// </summary>
/// <remarks>
/// Flujo: Captura de requisitos en solicitud y reporte en cierre de servicio.
/// Reglas: Conserva el snapshot EsDatoSensible y exige acceso restringido por titularidad bajo Ley 1581.
/// </remarks>
public class CitaRespuestaCampo
{
    public int Id { get; set; }

    public int CitaId { get; set; }
    public Cita Cita { get; set; } = null!;

    public int CampoActividadId { get; set; }
    public CampoActividad CampoActividad { get; set; } = null!;

    public string Valor { get; set; } = string.Empty;

    /// <summary>Copia inmutable del indicador de sensibilidad al momento de captura (Ley 1581).</summary>
    public bool EsDatoSensible { get; set; }

    public DateTime FechaRegistroUtc { get; set; } = DateTime.UtcNow;
}