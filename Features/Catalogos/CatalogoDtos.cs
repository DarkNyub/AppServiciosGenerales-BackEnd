namespace API.Features.Catalogos;

// --- DTOs DE RESPUESTA (LO QUE RECIBE FLUTTER) ---
public record CategoriaDto(int Id, string Nombre, string? ImagenUrl);
public record ActividadDto(int Id, string Nombre, int CategoriaId, int PrecioBase, bool RequiereEquipo, string? ImagenUrl);
public record MedioTransporteDto(int Id, string Nombre);

/// <summary>
/// Ciudad activa con su departamento, país, divisa y coordenadas de referencia.
/// </summary>
public record CiudadDto(
    int Id,
    string Nombre,
    string CodigoDane,
    string DepartamentoNombre,
    string PaisNombre,
    string Moneda,
    double Latitud,
    double Longitud
);

/// <summary>
/// Tarifa parametrizada de una Actividad dentro de una Ciudad específica.
/// </summary>
public record TarifaActividadCiudadDto(
    int Id,
    int ActividadId,
    int CiudadId,
    int PrecioBase,
    string RecargosJson,
    bool Activo
);

// --- DTOs DE CREACIÓN / ADMINISTRACIÓN ---
public record CrearCategoriaDto(string Nombre, string? ImagenUrl);
public record CrearActividadDto(string Nombre, int CategoriaId, int PrecioBase, bool RequiereEquipo, string? ImagenUrl);
public record CrearMedioTransporteDto(string Nombre);

public record GuardarTarifaActividadCiudadDto(
    int ActividadId,
    int CiudadId,
    int PrecioBase,
    string RecargosJson = "[]",
    bool Activo = true
);

// --- DTOs DE MEDIOS DE PAGO ---
public record MedioPagoDto(
    int Id,
    string Nombre,
    string Codigo,
    bool EsPorApi,
    string TipoIntegracion,
    bool AceptaMultiplesMonedas,
    string MonedaPorDefecto
);

public record CrearMedioPagoDto(
    string Nombre,
    string Codigo,
    bool EsPorApi,
    string TipoIntegracion,
    bool AceptaMultiplesMonedas = false,
    string MonedaPorDefecto = "COP",
    string? ConfiguracionJson = null
);

public record CambiarEstadoMedioPagoDto(bool Activo);