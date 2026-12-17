namespace API.Features.Catalogos;

/// <summary>
/// Catálogo dinámico de medios de transporte disponibles para operadores.
/// </summary>
/// <remarks>
/// Flujo: Registro de prestador y validación de compatibilidad con equipos en matching.
/// Reglas: Parametrizado en BD con ImagenUrl y PermiteEquipoPesado bajo principio OCP (cero hardcode).
/// </remarks>
public class MedioTransporte
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? ImagenUrl { get; set; }

    /// <summary>Indica si este medio puede atender actividades marcadas con RequiereEquipo = true.</summary>
    public bool PermiteEquipoPesado { get; set; } = true;

    public bool Activo { get; set; } = true;
}