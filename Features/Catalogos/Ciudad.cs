namespace API.Features.Catalogos;

/// <summary>
/// Catálogo de ciudades o municipios donde opera la plataforma, con coordenadas de referencia.
/// </summary>
/// <remarks>
/// Flujo: Cobertura operativa, cálculo de tarifas por ciudad y matching geográfico.
/// Reglas: Clave única (PaisId, CodigoDane) compatible con DIVIPOLA; semilla MVP solo Bogotá D.C. (11001).
/// </remarks>
public class Ciudad
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;

    public int DepartamentoId { get; set; }
    public Departamento Departamento { get; set; } = null!;

    public int PaisId { get; set; }
    public Pais Pais { get; set; } = null!;

    public string CodigoDane { get; set; } = string.Empty;
    public double Latitud { get; set; }
    public double Longitud { get; set; }
    public bool Activo { get; set; } = true;

    public ICollection<TarifaActividadCiudad> Tarifas { get; set; } = new List<TarifaActividadCiudad>();
}