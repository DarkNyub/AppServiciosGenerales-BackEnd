namespace API.Features.Catalogos;

/// <summary>
/// Catálogo maestro de países habilitados en la plataforma con código ISO y moneda base.
/// </summary>
/// <remarks>
/// Flujo: Jerarquía geográfica multi-país (OCP) y definición de divisa en tarifas.
/// Reglas: Iso2 único para ingesta idempotente; en MVP opera únicamente Colombia (CO / COP).
/// </remarks>
public class Pais
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string Iso2 { get; set; } = string.Empty;
    public string Iso3 { get; set; } = string.Empty;
    public string IndicativoTelefonico { get; set; } = string.Empty;
    public string Moneda { get; set; } = "COP";
    public bool Activo { get; set; } = true;

    public ICollection<Departamento> Departamentos { get; set; } = new List<Departamento>();
    public ICollection<Ciudad> Ciudades { get; set; } = new List<Ciudad>();
}