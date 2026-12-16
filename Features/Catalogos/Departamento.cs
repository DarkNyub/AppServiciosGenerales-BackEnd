namespace API.Features.Catalogos;

/// <summary>
/// Catálogo de departamentos o estados vinculados a un país con código oficial DIVIPOLA/ISO.
/// </summary>
/// <remarks>
/// Flujo: Jerarquía geográfica (País -> Departamento -> Ciudad).
/// Reglas: Clave única compuesta (PaisId, CodigoDane) preparada para ingesta futura del DANE.
/// </remarks>
public class Departamento
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;

    public int PaisId { get; set; }
    public Pais Pais { get; set; } = null!;

    public string CodigoDane { get; set; } = string.Empty;
    public string? Iso2 { get; set; }
    public bool Activo { get; set; } = true;

    public ICollection<Ciudad> Ciudades { get; set; } = new List<Ciudad>();
}