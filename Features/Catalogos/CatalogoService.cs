using System.Globalization;
using System.Text.Json;
using API.Shared.Enums;

namespace API.Features.Catalogos;

/// <summary>
/// Orquesta la creación y administración de catálogos dinámicos, tarifas, campos y parámetros del sistema.
/// </summary>
/// <remarks>
/// Flujo: Administración de catálogos y reglas operativas (OCP / Cero Hardcode).
/// Reglas: Valida integridad de tipos y JSON antes de persistir para permitir cambios en caliente sin recompilar.
/// </remarks>
public class CatalogoService
{
    private static readonly HashSet<string> TiposDatoCampoPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "TEXTO", "NUMERO", "BOOLEANO", "SELECCION", "FECHA"
    };

    private static readonly HashSet<string> TiposDatoParametroPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "ENTERO", "DECIMAL", "TEXTO", "BOOLEANO", "JSON"
    };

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
        var medio = new MedioTransporte
        {
            Nombre = dto.Nombre.Trim(),
            ImagenUrl = string.IsNullOrWhiteSpace(dto.ImagenUrl) ? null : dto.ImagenUrl.Trim(),
            Activo = true
        };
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

    /// <summary>
    /// Crea o actualiza un parámetro operativo o de UI en PostgreSQL validando su tipo de dato.
    /// </summary>
    /// <remarks>
    /// Flujo: Configuración en caliente del ecosistema (Cero Hardcode).
    /// Reglas: Normaliza la clave en MAYÚSCULAS y garantiza que Valor cumpla el formato de TipoDato.
    /// </remarks>
    public async Task<ParametroSistema> GuardarParametroSistemaAsync(GuardarParametroSistemaDto dto)
    {
        var clave = dto.Clave.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(clave))
            throw new ArgumentException("La clave del parámetro es obligatoria.");

        var valor = dto.Valor?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(valor))
            throw new ArgumentException("El valor del parámetro es obligatorio.");

        var tipoDato = dto.TipoDato.Trim().ToUpperInvariant();
        if (!TiposDatoParametroPermitidos.Contains(tipoDato))
            throw new ArgumentException("TipoDato inválido. Valores permitidos: ENTERO, DECIMAL, TEXTO, BOOLEANO, JSON.");

        ValidarValorSegunTipo(tipoDato, valor);

        var existente = await _repository.ObtenerParametroPorClaveAsync(clave);
        if (existente == null)
        {
            var nuevo = new ParametroSistema
            {
                Clave = clave,
                Valor = valor,
                TipoDato = tipoDato,
                EsPublico = dto.EsPublico,
                Descripcion = dto.Descripcion.Trim(),
                Activo = dto.Activo
            };
            await _repository.GuardarParametroAsync(nuevo, esNuevo: true);
            return nuevo;
        }

        existente.Valor = valor;
        existente.TipoDato = tipoDato;
        existente.EsPublico = dto.EsPublico;
        existente.Descripcion = dto.Descripcion.Trim();
        existente.Activo = dto.Activo;
        await _repository.GuardarParametroAsync(existente, esNuevo: false);
        return existente;
    }

    /// <summary>
    /// Crea o actualiza un campo configurable de formulario para una Actividad activa.
    /// </summary>
    /// <remarks>
    /// Flujo: Parametrización de formularios de solicitud y cierre (OCP / Ley 1581).
    /// Reglas: Valida TipoDato permitido, exige arreglo JSON no vacío en SELECCION y normaliza Clave.
    /// </remarks>
    public async Task<CampoActividad> GuardarCampoActividadAsync(int actividadId, GuardarCampoActividadDto dto)
    {
        if (!await _repository.ExisteActividadActivaAsync(actividadId))
            throw new ArgumentException("La actividad indicada no existe o está inactiva.");

        if (!Enum.IsDefined(dto.Etapa))
            throw new ArgumentException("La etapa del formulario no es válida.");

        var clave = dto.Clave.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(clave))
            throw new ArgumentException("La clave técnica del campo es obligatoria.");

        var etiqueta = dto.Etiqueta.Trim();
        if (string.IsNullOrWhiteSpace(etiqueta))
            throw new ArgumentException("La etiqueta visible del campo es obligatoria.");

        var tipoDato = dto.TipoDato.Trim().ToUpperInvariant();
        if (!TiposDatoCampoPermitidos.Contains(tipoDato))
            throw new ArgumentException("TipoDato inválido. Valores permitidos: TEXTO, NUMERO, BOOLEANO, SELECCION, FECHA.");

        string? opcionesJson = null;
        if (tipoDato == "SELECCION")
        {
            if (string.IsNullOrWhiteSpace(dto.OpcionesJson))
                throw new ArgumentException("Los campos tipo SELECCION requieren OpcionesJson con al menos una opción.");

            try
            {
                var opciones = JsonSerializer.Deserialize<List<string>>(dto.OpcionesJson);
                if (opciones == null || opciones.Count == 0 || opciones.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException("OpcionesJson debe ser un arreglo JSON de textos no vacíos.");

                opcionesJson = JsonSerializer.Serialize(opciones.Select(o => o.Trim()).Distinct().ToList());
            }
            catch (JsonException)
            {
                throw new ArgumentException("OpcionesJson no tiene un formato JSON válido.");
            }
        }

        var existente = await _repository.ObtenerCampoActividadAsync(actividadId, dto.Etapa, clave);
        if (existente == null)
        {
            var nuevo = new CampoActividad
            {
                ActividadId = actividadId,
                Etapa = dto.Etapa,
                Clave = clave,
                Etiqueta = etiqueta,
                TipoDato = tipoDato,
                OpcionesJson = opcionesJson,
                Requerido = dto.Requerido,
                EsDatoSensible = dto.EsDatoSensible,
                Orden = dto.Orden,
                Activo = dto.Activo
            };
            await _repository.GuardarCampoActividadAsync(nuevo, esNuevo: true);
            return nuevo;
        }

        existente.Etiqueta = etiqueta;
        existente.TipoDato = tipoDato;
        existente.OpcionesJson = opcionesJson;
        existente.Requerido = dto.Requerido;
        existente.EsDatoSensible = dto.EsDatoSensible;
        existente.Orden = dto.Orden;
        existente.Activo = dto.Activo;
        await _repository.GuardarCampoActividadAsync(existente, esNuevo: false);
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
            ImagenUrl = string.IsNullOrWhiteSpace(dto.ImagenUrl) ? null : dto.ImagenUrl.Trim(),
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

    private static void ValidarValorSegunTipo(string tipoDato, string valor)
    {
        switch (tipoDato)
        {
            case "ENTERO":
                if (!int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    throw new ArgumentException("El valor debe ser un número entero válido.");
                break;

            case "DECIMAL":
                if (!decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
                    throw new ArgumentException("El valor debe ser un número decimal válido.");
                break;

            case "BOOLEANO":
                if (!string.Equals(valor, "true", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(valor, "false", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("El valor debe ser 'true' o 'false'.");
                break;

            case "JSON":
                try
                {
                    using var _ = JsonDocument.Parse(valor);
                }
                catch (JsonException)
                {
                    throw new ArgumentException("El valor no tiene un formato JSON válido.");
                }
                break;
        }
    }
}