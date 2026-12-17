using API.Data;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Catalogos;

/// <summary>
/// Gestiona la persistencia y consulta de catálogos dinámicos y parámetros del sistema en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Catálogos del ecosistema (Categorías, Actividades, Campos dinámicos, Ciudades, Tarifas, Parámetros, Transporte y Medios de Pago).
/// Reglas: Filtra registros activos desde BD bajo principio OCP (cero hardcode).
/// </remarks>
public class CatalogoRepository
{
    private readonly AppDbContext _context;

    public CatalogoRepository(AppDbContext context)
    {
        _context = context;
    }

    // --- LECTURAS (GET) ---
    public async Task<List<Categoria>> ObtenerCategoriasAsync() =>
        await _context.Categorias.Where(c => c.Activo).ToListAsync();

    public async Task<List<Actividad>> ObtenerActividadesAsync() =>
        await _context.Actividades.Include(a => a.Categoria).Where(a => a.Activo).ToListAsync();

    public async Task<List<MedioTransporte>> ObtenerMediosTransporteAsync() =>
        await _context.MediosTransporte.Where(m => m.Activo).ToListAsync();

    public async Task<List<Ciudad>> ObtenerCiudadesActivasAsync() =>
        await _context.Ciudades
            .Include(c => c.Departamento)
            .Include(c => c.Pais)
            .Where(c => c.Activo && c.Departamento.Activo && c.Pais.Activo)
            .OrderBy(c => c.Nombre)
            .AsNoTracking()
            .ToListAsync();

    public async Task<bool> ExisteActividadActivaAsync(int actividadId) =>
        await _context.Actividades.AnyAsync(a => a.Id == actividadId && a.Activo);

    public async Task<bool> ExisteCiudadActivaAsync(int ciudadId) =>
        await _context.Ciudades.AnyAsync(c => c.Id == ciudadId && c.Activo);

    public async Task<TarifaActividadCiudad?> ObtenerTarifaAsync(int actividadId, int ciudadId) =>
        await _context.TarifasActividadCiudad
            .FirstOrDefaultAsync(t => t.ActividadId == actividadId && t.CiudadId == ciudadId);

    // --- PARÁMETROS DEL SISTEMA (CERO HARDCODE) ---
    public async Task<List<ParametroSistema>> ObtenerParametrosPublicosAsync() =>
        await _context.ParametrosSistema
            .AsNoTracking()
            .Where(p => p.Activo && p.EsPublico)
            .OrderBy(p => p.Clave)
            .ToListAsync();

    public async Task<ParametroSistema?> ObtenerParametroPorClaveAsync(string clave) =>
        await _context.ParametrosSistema
            .FirstOrDefaultAsync(p => p.Clave == clave);

    public async Task GuardarParametroAsync(ParametroSistema parametro, bool esNuevo)
    {
        if (esNuevo)
            _context.ParametrosSistema.Add(parametro);
        else
            _context.ParametrosSistema.Update(parametro);

        await _context.SaveChangesAsync();
    }

    // --- CAMPOS CONFIGURABLES POR ACTIVIDAD (OCP / LEY 1581) ---
    public async Task<List<CampoActividad>> ObtenerCamposPorActividadAsync(int actividadId, EtapaFormulario? etapa = null)
    {
        var query = _context.CamposActividad
            .AsNoTracking()
            .Where(c => c.ActividadId == actividadId && c.Activo);

        if (etapa.HasValue)
            query = query.Where(c => c.Etapa == etapa.Value);

        return await query
            .OrderBy(c => c.Etapa)
            .ThenBy(c => c.Orden)
            .ThenBy(c => c.Id)
            .ToListAsync();
    }

    public async Task<CampoActividad?> ObtenerCampoActividadAsync(int actividadId, EtapaFormulario etapa, string clave) =>
        await _context.CamposActividad
            .FirstOrDefaultAsync(c => c.ActividadId == actividadId && c.Etapa == etapa && c.Clave == clave);

    public async Task GuardarCampoActividadAsync(CampoActividad campo, bool esNuevo)
    {
        if (esNuevo)
            _context.CamposActividad.Add(campo);
        else
            _context.CamposActividad.Update(campo);

        await _context.SaveChangesAsync();
    }

    // --- ESCRITURAS (POST / UPSERT) ---
    public async Task CrearCategoriaAsync(Categoria categoria)
    {
        _context.Categorias.Add(categoria);
        await _context.SaveChangesAsync();
    }

    public async Task CrearActividadAsync(Actividad actividad)
    {
        _context.Actividades.Add(actividad);
        await _context.SaveChangesAsync();
    }

    public async Task CrearMedioTransporteAsync(MedioTransporte medio)
    {
        _context.MediosTransporte.Add(medio);
        await _context.SaveChangesAsync();
    }

    public async Task GuardarTarifaAsync(TarifaActividadCiudad tarifa, bool esNueva)
    {
        if (esNueva)
            _context.TarifasActividadCiudad.Add(tarifa);
        else
            _context.TarifasActividadCiudad.Update(tarifa);

        await _context.SaveChangesAsync();
    }

    // --- MEDIOS DE PAGO ---
    public async Task<List<MedioPago>> ObtenerMediosPagoActivosAsync() =>
        await _context.MediosPago.Where(m => m.Activo).ToListAsync();

    public async Task<MedioPago?> ObtenerMedioPagoPorIdAsync(int id) =>
        await _context.MediosPago.FindAsync(id);

    public async Task CrearMedioPagoAsync(MedioPago medioPago)
    {
        _context.MediosPago.Add(medioPago);
        await _context.SaveChangesAsync();
    }

    public async Task ActualizarMedioPagoAsync(MedioPago medioPago)
    {
        _context.MediosPago.Update(medioPago);
        await _context.SaveChangesAsync();
    }
}