using System.Text.Json;

namespace API.Features.Catalogos;

/// <summary>
/// Orquesta la creación y administración de catálogos dinámicos y tarifas por ciudad.
/// </summary>
/// <remarks>
/// Flujo: Administración de catálogos (OCP).
/// Reglas: Valida integridad de RecargosJson y habilita nuevos verticales o ciudades sin recompilar.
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

    /// <summary>
    /// Crea o actualiza la tarifa oficial de una Actividad en una Ciudad activa.
    /// </summary>
    /// <remarks>
    /// Flujo: Parametrización financiera multi-ciudad.
    /// Reglas: Exige PrecioBase > 0 y verifica que RecargosJson sea un arreglo JSON válido.
    /// </remarks>
    public async Task<TarifaActividadCiudad> GuardarTarifaActividadCiudadAsync(GuardarTarifaActividadCiudadDto dto)
    {
        if (dto.PrecioBase <= 0)
            throw new ArgumentException("El precio base debe ser mayor a cero (COP).");

        if (!await _repository.ExisteActividadActivaAsync(dto.ActividadId))
            throw new ArgumentException("La actividad indicada no existe o está inactiva.");

        if (!await _repository.ExisteCiudadActivaAsync(dto.CiudadId))
            throw new ArgumentException("La ciudad indicada no existe o está inactiva.");

        var recargosJson = string.IsNullOrWhiteSpace(dto.RecargosJson) ? "[]" : dto.RecargosJson.Trim();
        try
        {
            using var doc = JsonDocument.Parse(recargosJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                throw new ArgumentException("RecargosJson debe ser un arreglo JSON válido.");
        }
        catch (JsonException)
        {
            throw new ArgumentException("RecargosJson no tiene un formato JSON válido.");
        }

        var existente = await _repository.ObtenerTarifaAsync(dto.ActividadId, dto.CiudadId);
        if (existente == null)
        {
            var nueva = new TarifaActividadCiudad
            {
                ActividadId = dto.ActividadId,
                CiudadId = dto.CiudadId,
                PrecioBase = dto.PrecioBase,
                RecargosJson = recargosJson,
                Activo = dto.Activo
            };
            await _repository.GuardarTarifaAsync(nueva, esNueva: true);
            return nueva;
        }

        existente.PrecioBase = dto.PrecioBase;
        existente.RecargosJson = recargosJson;
        existente.Activo = dto.Activo;
        await _repository.GuardarTarifaAsync(existente, esNueva: false);
        return existente;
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