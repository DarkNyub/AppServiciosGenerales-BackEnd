using API.Features.Usuarios;
using API.Shared.Enums;

namespace API.Features.Citas;

/// <summary>
/// Persiste la calificación y comentario bidireccional (Cliente <-> Operador) al finalizar una Cita.
/// </summary>
/// <remarks>
/// Flujo: Etapa de cierre y calidad operativa posterior a EstadoCita.Finalizada.
/// Reglas: Índice único (CitaId, AutorUsuarioId) para impedir calificaciones duplicadas; puntaje 1..5 validado en servidor.
/// </remarks>
public class CitaCalificacion
{
    public int Id { get; set; }

    public int CitaId { get; set; }
    public Cita Cita { get; set; } = null!;

    public int AutorUsuarioId { get; set; }
    public Usuario AutorUsuario { get; set; } = null!;

    public int EvaluadoUsuarioId { get; set; }
    public Usuario EvaluadoUsuario { get; set; } = null!;

    /// <summary>Rol desde el cual se emitió la calificación (Cliente u Operador).</summary>
    public RolUsuario RolAutor { get; set; }

    /// <summary>Calificación entera entre 1 y 5.</summary>
    public int Puntaje { get; set; }

    public string? Comentario { get; set; }

    public DateTime FechaCreacionUtc { get; set; } = DateTime.UtcNow;
}