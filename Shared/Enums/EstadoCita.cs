namespace API.Shared.Enums;

/// <summary>
/// Define la máquina de estados oficial del ciclo de vida de una Cita.
/// </summary>
/// <remarks>
/// Flujo: Pendiente -> Asignada -> EnCamino -> EnSitio (ventana UTC) -> EnCurso -> Finalizada (o Cancelada).
/// Reglas: Conserva los códigos 1..5 existentes por retrocompatibilidad con registros históricos en Neon.
/// </remarks>
public enum EstadoCita
{
    Pendiente = 1,
    Asignada = 2,
    EnCamino = 3,
    Finalizada = 4,
    Cancelada = 5,
    EnSitio = 6,
    EnCurso = 7
}