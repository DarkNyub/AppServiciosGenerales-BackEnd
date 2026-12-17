using API.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace API.Features.Catalogos;

/// <summary>
/// Expone los catálogos dinámicos y parámetros públicos activos para las apps móviles y administración.
/// </summary>
/// <remarks>
/// Flujo: Exploración de servicios, formularios dinámicos, cobertura por ciudad, parámetros UI y registro de prestadores.
/// Reglas: Entrega únicamente registros activos desde PostgreSQL (cero hardcode) y exige rol Administrador para escritura.
/// </remarks>
[ApiController]
[Route("api/[controller]")]
public class CatalogosController : ControllerBase
{
    private readonly CatalogoService _service;
    private readonly CatalogoRepository _repository;

    public CatalogosController(CatalogoService service, CatalogoRepository repository)
    {
        _service = service;
        _repository = repository;
    }

    [HttpGet("categorias")]
    public async Task<IActionResult> ObtenerCategorias()
    {
        var categorias = await _repository.ObtenerCategoriasAsync();
        var dtos = categorias.Select(c => new CategoriaDto(c.Id, c.Nombre, c.ImagenUrl));
        return Ok(dtos);
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("categorias")]
    public async Task<IActionResult> CrearCategoria([FromBody] CrearCategoriaDto dto) =>
        Ok(await _service.CrearCategoriaAsync(dto));

    [HttpGet("actividades")]
    public async Task<IActionResult> ObtenerActividades()
    {
        var actividades = await _repository.ObtenerActividadesAsync();
        var dtos = actividades.Select(a => new ActividadDto(a.Id, a.Nombre, a.CategoriaId, a.PrecioBase, a.RequiereEquipo, a.ImagenUrl));
        return Ok(dtos);
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("actividades")]
    public async Task<IActionResult> CrearActividad([FromBody] CrearActividadDto dto) =>
        Ok(await _service.CrearActividadAsync(dto));

    /// <summary>
    /// Devuelve los campos configurables activos de una Actividad (filtrables por etapa Solicitud o Cierre).
    /// </summary>
    [HttpGet("actividades/{actividadId:int}/campos")]
    public async Task<IActionResult> ObtenerCamposActividad(int actividadId, [FromQuery] EtapaFormulario? etapa = null)
    {
        var campos = await _repository.ObtenerCamposPorActividadAsync(actividadId, etapa);
        var dtos = campos.Select(c => new CampoActividadDto(
            c.Id,
            c.ActividadId,
            c.Etapa,
            c.Clave,
            c.Etiqueta,
            c.TipoDato,
            c.OpcionesJson,
            c.Requerido,
            c.EsDatoSensible,
            c.Orden
        ));
        return Ok(dtos);
    }

    /// <summary>
    /// Crea o actualiza un campo dinámico para el formulario de una Actividad (uso exclusivo de Administrador).
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPost("actividades/{actividadId:int}/campos")]
    public async Task<IActionResult> GuardarCampoActividad(int actividadId, [FromBody] GuardarCampoActividadDto dto)
    {
        try
        {
            var campo = await _service.GuardarCampoActividadAsync(actividadId, dto);
            return Ok(new CampoActividadDto(
                campo.Id,
                campo.ActividadId,
                campo.Etapa,
                campo.Clave,
                campo.Etiqueta,
                campo.TipoDato,
                campo.OpcionesJson,
                campo.Requerido,
                campo.EsDatoSensible,
                campo.Orden
            ));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Devuelve los parámetros públicos activos (umbrales operativos y listas UI) gobernados desde BD.
    /// </summary>
    [HttpGet("parametros-publicos")]
    public async Task<IActionResult> ObtenerParametrosPublicos()
    {
        var parametros = await _repository.ObtenerParametrosPublicosAsync();
        var dtos = parametros.Select(p => new ParametroSistemaDto(
            p.Clave,
            p.Valor,
            p.TipoDato,
            p.Descripcion
        ));
        return Ok(dtos);
    }

    /// <summary>
    /// Crea o actualiza un parámetro operativo o de UI en caliente (uso exclusivo de Administrador).
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPost("parametros")]
    public async Task<IActionResult> GuardarParametro([FromBody] GuardarParametroSistemaDto dto)
    {
        try
        {
            var parametro = await _service.GuardarParametroSistemaAsync(dto);
            return Ok(new ParametroSistemaDto(
                parametro.Clave,
                parametro.Valor,
                parametro.TipoDato,
                parametro.Descripcion
            ));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
    }

    [HttpGet("medios-transporte")]
    public async Task<IActionResult> ObtenerMediosTransporte()
    {
        var medios = await _repository.ObtenerMediosTransporteAsync();
        return Ok(medios.Select(m => new MedioTransporteDto(m.Id, m.Nombre, m.ImagenUrl)));
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("medios-transporte")]
    public async Task<IActionResult> CrearMedioTransporte([FromBody] CrearMedioTransporteDto dto) =>
        Ok(await _service.CrearMedioTransporteAsync(dto));

    /// <summary>
    /// Devuelve las ciudades activas con su departamento, país, divisa y coordenadas.
    /// </summary>
    [HttpGet("ciudades")]
    public async Task<IActionResult> ObtenerCiudades()
    {
        var ciudades = await _repository.ObtenerCiudadesActivasAsync();
        var dtos = ciudades.Select(c => new CiudadDto(
            c.Id,
            c.Nombre,
            c.CodigoDane,
            c.Departamento.Nombre,
            c.Pais.Nombre,
            c.Pais.Moneda,
            c.Latitud,
            c.Longitud
        ));
        return Ok(dtos);
    }

    /// <summary>
    /// Crea o actualiza la tarifa base y recargos JSONB de una actividad en una ciudad.
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPost("tarifas")]
    public async Task<IActionResult> GuardarTarifa([FromBody] GuardarTarifaActividadCiudadDto dto)
    {
        try
        {
            var tarifa = await _service.GuardarTarifaActividadCiudadAsync(dto);
            return Ok(new TarifaActividadCiudadDto(
                tarifa.Id,
                tarifa.ActividadId,
                tarifa.CiudadId,
                tarifa.PrecioBase,
                tarifa.RecargosJson,
                tarifa.Activo
            ));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { Mensaje = ex.Message });
        }
    }

    /// <summary>
    /// Devuelve únicamente los medios de pago activos configurados en base de datos (con su ImagenUrl).
    /// </summary>
    [HttpGet("medios-pago")]
    public async Task<IActionResult> ObtenerMediosPago()
    {
        var medios = await _repository.ObtenerMediosPagoActivosAsync();
        var dtos = medios.Select(m => new MedioPagoDto(
            m.Id,
            m.Nombre,
            m.Codigo,
            m.EsPorApi,
            m.TipoIntegracion,
            m.AceptaMultiplesMonedas,
            m.MonedaPorDefecto,
            m.ImagenUrl
        ));
        return Ok(dtos);
    }

    [Authorize(Roles = "Administrador")]
    [HttpPost("medios-pago")]
    public async Task<IActionResult> CrearMedioPago([FromBody] CrearMedioPagoDto dto) =>
        Ok(await _service.CrearMedioPagoAsync(dto));

    /// <summary>
    /// Permite activar o desactivar un medio de pago en caliente sin recompilar.
    /// </summary>
    [Authorize(Roles = "Administrador")]
    [HttpPatch("medios-pago/{id:int}/estado")]
    public async Task<IActionResult> CambiarEstadoMedioPago(int id, [FromBody] CambiarEstadoMedioPagoDto dto)
    {
        var actualizado = await _service.CambiarEstadoMedioPagoAsync(id, dto.Activo);
        if (!actualizado) return NotFound(new { Mensaje = "Medio de pago no encontrado." });

        return Ok(new { Mensaje = $"Medio de pago {(dto.Activo ? "habilitado" : "deshabilitado")} correctamente." });
    }
}