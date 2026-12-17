namespace API.Features.Catalogos;

/// <summary>
/// Almacena parámetros operativos y listas de opciones gobernados desde PostgreSQL sin recompilar.
/// </summary>
/// <remarks>
/// Flujo: Reglas de negocio dinámicas en Backend y opciones de UI en App Cliente / App Prestador.
/// Reglas: Cumple principio OCP (Cero Hardcode); solo los registros con EsPublico=true se exponen a clientes móviles.
/// </remarks>
public class ParametroSistema
{
    public int Id { get; set; }

    /// <summary>Clave técnica única en MAYUSCULAS_SNAKE_CASE (ej: MAXIMO_DIAS_RECURRENCIA, TIPOS_EDIFICIO).</summary>
    public string Clave { get; set; } = string.Empty;

    /// <summary>Valor serializado según TipoDato (texto, entero, decimal, booleano o arreglo JSON).</summary>
    public string Valor { get; set; } = string.Empty;

    /// <summary>Tipo del valor para validación estricta: ENTERO, DECIMAL, TEXTO, BOOLEANO o JSON.</summary>
    public string TipoDato { get; set; } = "TEXTO";

    /// <summary>Si es true, el parámetro se expone en GET /api/Catalogos/parametros-publicos para Flutter.</summary>
    public bool EsPublico { get; set; } = true;

    /// <summary>Descripción funcional en español para entendimiento operativo y futuro Backoffice.</summary>
    public string Descripcion { get; set; } = string.Empty;

    public bool Activo { get; set; } = true;
}