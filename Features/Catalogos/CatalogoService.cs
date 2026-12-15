namespace API.Features.Catalogos;

/// <summary>
/// Orquesta la creación y administración de catálogos dinámicos del sistema.
/// </summary>
/// <remarks>
/// Flujo: Administración de catálogos (OCP).
/// Reglas: Normaliza códigos en mayúsculas y habilita nuevos verticales sin recompilar.
/// </remarks>
public class CatalogoService
{
    private readonly CatalogoRepository _repository;

    public CatalogoService(CatalogoRepository repository)
    {
        _repository = repository;
    }

    public async Task<Categoria> CrearCategoriaAsync(CrearCategoriaDto dto)
    {
        var categoria = new Categoria
        {
            Nombre = dto.Nombre.Trim(),
            ImagenUrl = dto.ImagenUrl,
            Activo = true
        };
        await _repository.CrearCategoriaAsync(categoria);
        return categoria;
    }

    public async Task<Actividad> CrearActividadAsync(CrearActividadDto dto)
    {
        var actividad = new Actividad
        {
            Nombre = dto.Nombre.Trim(),
            CategoriaId = dto.CategoriaId,
            PrecioBase = dto.PrecioBase,
            RequiereEquipo = dto.RequiereEquipo,
            ImagenUrl = dto.ImagenUrl,
            Activo = true
        };
        await _repository.CrearActividadAsync(actividad);
        return actividad;
    }

    public async Task<MedioTransporte> CrearMedioTransporteAsync(CrearMedioTransporteDto dto)
    {
        var medio = new MedioTransporte { Nombre = dto.Nombre.Trim(), Activo = true };
        await _repository.CrearMedioTransporteAsync(medio);
        return medio;
    }

    public async Task<MedioPago> CrearMedioPagoAsync(CrearMedioPagoDto dto)
    {
        var medioPago = new MedioPago
        {
            Nombre = dto.Nombre.Trim(),
            Codigo = dto.Codigo.Trim().ToUpperInvariant(),
            EsPorApi = dto.EsPorApi,
            TipoIntegracion = dto.TipoIntegracion.Trim(),
            AceptaMultiplesMonedas = dto.AceptaMultiplesMonedas,
            MonedaPorDefecto = dto.MonedaPorDefecto.Trim().ToUpperInvariant(),
            ConfiguracionJson = dto.ConfiguracionJson,
            Activo = true
        };

        await _repository.CrearMedioPagoAsync(medioPago);
        return medioPago;
    }

    public async Task<bool> CambiarEstadoMedioPagoAsync(int id, bool activo)
    {
        var medioPago = await _repository.ObtenerMedioPagoPorIdAsync(id);
        if (medioPago == null) return false;

        medioPago.Activo = activo;
        await _repository.ActualizarMedioPagoAsync(medioPago);
        return true;
    }
}