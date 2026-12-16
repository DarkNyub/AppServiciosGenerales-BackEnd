using System.ComponentModel.DataAnnotations.Schema;

namespace API.Features.Catalogos;

/// <summary>
/// Parametrización OCP de tarifa base y recargos JSONB de una Actividad en una Ciudad específica.
/// </summary>
/// <remarks>
/// Flujo: Motor de cotización y creación de Citas 100 % en servidor.
/// Reglas: Montos enteros en COP; los recargos variables (movilidad, insumos, etc.) viven en RecargosJson (jsonb).
/// </remarks>
public class TarifaActividadCiudad
{
    public int Id { get; set; }

    public int ActividadId { get; set; }
    public Actividad Actividad { get; set; } = null!;

    public int CiudadId { get; set; }
    public Ciudad Ciudad { get; set; } = null!;

    /// <summary>Tarifa base vigente para esta actividad en esta ciudad (COP).</summary>
    public int PrecioBase { get; set; }

    /// <summary>Arreglo JSONB de recargos aplicables: [{"codigo":"...","concepto":"...","valor":15000}].</summary>
    [Column(TypeName = "jsonb")]
    public string RecargosJson { get; set; } = "[]";

    public bool Activo { get; set; } = true;
}