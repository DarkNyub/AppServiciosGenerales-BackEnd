namespace API.Features.Catalogos;

public class CatalogoService
{
    private readonly CatalogoRepository _repository;

    public CatalogoService(CatalogoRepository repository)
    {
        _repository = repository;
    }

    public async Task<Categoria> CrearCategoriaAsync(CrearCategoriaDto dto)
    {
        var categoria = new Categoria { 
            Nombre = dto.Nombre, 
            ImagenUrl = dto.ImagenUrl, // Asignamos la imagen
            Activo = true 
        };
        await _repository.CrearCategoriaAsync(categoria);
        return categoria;
    }

    public async Task<Actividad> CrearActividadAsync(CrearActividadDto dto)
    {
        var actividad = new Actividad 
        { 
            Nombre = dto.Nombre, 
            CategoriaId = dto.CategoriaId, 
            PrecioBase = dto.PrecioBase, 
            RequiereEquipo = dto.RequiereEquipo,
            ImagenUrl = dto.ImagenUrl, // Asignamos la imagen
            Activo = true 
        };
        await _repository.CrearActividadAsync(actividad);
        return actividad;
    }

    public async Task<MedioTransporte> CrearMedioTransporteAsync(CrearMedioTransporteDto dto)
    {
        var medio = new MedioTransporte { Nombre = dto.Nombre, Activo = true };
        await _repository.CrearMedioTransporteAsync(medio);
        return medio;
    }

    public async Task<TipoOperador> CrearTipoOperadorAsync(CrearTipoOperadorDto dto)
    {
        var tipo = new TipoOperador { Nombre = dto.Nombre, Activo = true };
        await _repository.CrearTipoOperadorAsync(tipo);
        return tipo;
    }
    public async Task<MedioPago> CrearMedioPagoAsync(CrearMedioPagoDto dto)
    {
        var medioPago = new MedioPago
        {
            Nombre = dto.Nombre,
            Codigo = dto.Codigo.ToUpperInvariant(),
            EsPorApi = dto.EsPorApi,
            TipoIntegracion = dto.TipoIntegracion,
            AceptaMultiplesMonedas = dto.AceptaMultiplesMonedas,
            MonedaPorDefecto = dto.MonedaPorDefecto,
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