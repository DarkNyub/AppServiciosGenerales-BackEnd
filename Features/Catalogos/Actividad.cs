using API.Features.Usuarios;

namespace API.Features.Catalogos;

/// <summary>
/// Representa un servicio parametrizable perteneciente a una categoría del catálogo.
/// </summary>
/// <remarks>
/// Flujo: Catálogo multi-vertical (OCP) y emparejamiento de Citas.
/// Reglas: Gobierna nuevos verticales desde BD sin tocar código fuente; se enlaza M:N con Operadores y tarifas por ciudad.
/// </remarks>
public class Actividad
{
    public int Id { get; set; }
    public string Nombre { get; set; } = string.Empty;

    public int CategoriaId { get; set; }
    public Categoria Categoria { get; set; } = null!;

    public int PrecioBase { get; set; }
    public bool RequiereEquipo { get; set; }
    public string? ImagenUrl { get; set; }
    public bool Activo { get; set; } = true;

    public ICollection<OperadorActividad> OperadorActividades { get; set; } = new List<OperadorActividad>();
    public ICollection<TarifaActividadCiudad> TarifasPorCiudad { get; set; } = new List<TarifaActividadCiudad>();
    public ICollection<CampoActividad> CamposFormulario { get; set; } = new List<CampoActividad>();
}