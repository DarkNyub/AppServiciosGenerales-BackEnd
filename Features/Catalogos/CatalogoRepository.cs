using API.Data;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Catalogos;

/// <summary>
/// Gestiona la persistencia y consulta de catálogos dinámicos activos en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Catálogos del ecosistema (Categorías, Actividades, Transporte y Medios de Pago).
/// Reglas: Filtra registros activos desde BD bajo principio OCP multi-vertical.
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

    // --- ESCRITURAS (POST) ---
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