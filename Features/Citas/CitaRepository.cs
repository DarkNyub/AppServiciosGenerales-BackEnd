using API.Data;
using API.Features.Catalogos;
using API.Features.Usuarios;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Citas;

/// <summary>
/// Gestiona el acceso a datos de Citas, ciudades activas y tarifas configuradas en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Cotización, solicitud, asignación y cierre de servicios.
/// Reglas: Consulta únicamente actividades, ciudades, tarifas y medios de pago activos en PostgreSQL.
/// </remarks>
public class CitaRepository
{
    private readonly AppDbContext _context;

    public CitaRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Cita?> ObtenerPorIdAsync(int id) =>
        await _context.Citas.FindAsync(id);

    public async Task<Actividad?> ObtenerActividadActivaAsync(int actividadId) =>
        await _context.Actividades
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == actividadId && a.Activo);

    public async Task<Ciudad?> ObtenerCiudadActivaPorIdAsync(int ciudadId) =>
        await _context.Ciudades
            .Include(c => c.Pais)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == ciudadId && c.Activo && c.Departamento.Activo && c.Pais.Activo);

    public async Task<List<Ciudad>> ObtenerCiudadesActivasAsync() =>
        await _context.Ciudades
            .Include(c => c.Pais)
            .AsNoTracking()
            .Where(c => c.Activo && c.Departamento.Activo && c.Pais.Activo)
            .ToListAsync();

    public async Task<TarifaActividadCiudad?> ObtenerTarifaActivaAsync(int actividadId, int ciudadId) =>
        await _context.TarifasActividadCiudad
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.ActividadId == actividadId && t.CiudadId == ciudadId && t.Activo);

    public async Task<bool> ExisteMedioPagoActivoAsync(int medioPagoId) =>
        await _context.MediosPago.AnyAsync(m => m.Id == medioPagoId && m.Activo);

    public async Task CrearAsync(Cita cita)
    {
        _context.Citas.Add(cita);
        await _context.SaveChangesAsync();
    }

    public async Task ActualizarAsync(Cita cita)
    {
        _context.Citas.Update(cita);
        await _context.SaveChangesAsync();
    }

    public async Task<int?> ObtenerClienteIdPorUsuarioIdAsync(int usuarioId)
    {
        var cliente = await _context.Clientes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.UsuarioId == usuarioId);
        return cliente?.Id;
    }

    public async Task<Operador?> ObtenerOperadorConActividadesPorUsuarioIdAsync(int usuarioId) =>
        await _context.Operadores
            .Include(o => o.OperadorActividades)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.UsuarioId == usuarioId);
}