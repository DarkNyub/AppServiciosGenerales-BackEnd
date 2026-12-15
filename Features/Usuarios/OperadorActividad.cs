using API.Features.Catalogos;

namespace API.Features.Usuarios;

/// <summary>
/// Tabla intermedia muchos-a-muchos que vincula a un Operador con las Actividades que puede prestar.
/// </summary>
/// <remarks>
/// Flujo: Registro de prestador y filtrado de candidatos en el matching de Citas.
/// Reglas: Reemplaza la tabla desconectada TiposOperador y habilita soporte multi-vertical OCP.
/// </remarks>
public class OperadorActividad
{
    public int OperadorId { get; set; }
    public Operador Operador { get; set; } = null!;

    public int ActividadId { get; set; }
    public Actividad Actividad { get; set; } = null!;

    public bool Activo { get; set; } = true;
    public DateTime FechaAsignacionUtc { get; set; } = DateTime.UtcNow;
}