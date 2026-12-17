using API.Data;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Citas;

/// <summary>
/// Gestiona el acceso a datos de Citas, tarifas, campos dinámicos y respuestas protegidas en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Cotización, solicitud única/recurrente, consulta de respuestas Ley 1581, cancelación, asignación y cierre.
/// Reglas: Consulta únicamente catálogos activos y persiste lotes recurrentes de forma transaccional.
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

    public async Task<Cita?> ObtenerConRespuestasPorIdAsync(int id) =>
        await _context.Citas
            .Include(c => c.RespuestasCampos)
                .ThenInclude(r => r.CampoActividad)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<List<Cita>> ObtenerSubsecuentesCancelablesAsync(
        Guid grupoRecurrenciaId,
        int clienteId,
        DateTime desdeFechaUtc) =>
        await _context.Citas
            .Where(c =>
                c.GrupoRecurrenciaId == grupoRecurrenciaId &&
                c.ClienteId == clienteId &&
                c.FechaProgramada >= desdeFechaUtc &&
                (c.Estado == EstadoCita.Pendiente || c.Estado == EstadoCita.Asignada))
            .OrderBy(c => c.FechaProgramada)
            .ToListAsync();

    public async Task<Actividad?> ObtenerActividadActivaAsync(int actividadId) =>
        await _context.Actividades
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == actividadId && a.Activo);

    public async Task<List<CampoActividad>> ObtenerCamposActivosPorActividadYEtapaAsync(
        int actividadId,
        EtapaFormulario etapa) =>
        await _context.CamposActividad
            .AsNoTracking()
            .Where(c => c.ActividadId == actividadId && c.Etapa == etapa && c.Activo)
            .OrderBy(c => c.Orden)
            .ThenBy(c => c.Id)
            .ToListAsync();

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

    public async Task CrearMultiplesAsync(List<Cita> citas)
    {
        _context.Citas.AddRange(citas);
        await _context.SaveChangesAsync();
    }

    public async Task ActualizarAsync(Cita cita)
    {
        _context.Citas.Update(cita);
        await _context.SaveChangesAsync();
    }

    public async Task GuardarCambiosAsync() =>
        await _context.SaveChangesAsync();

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

    /// <summary>
    /// Consulta en un solo viaje a PostgreSQL los parámetros operativos activos solicitados por clave.
    /// </summary>
    public async Task<Dictionary<string, string>> ObtenerParametrosActivosPorClavesAsync(IEnumerable<string> claves)
    {
        var clavesNormalizadas = claves
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct()
            .ToList();

        return await _context.ParametrosSistema
            .AsNoTracking()
            .Where(p => p.Activo && clavesNormalizadas.Contains(p.Clave))
            .ToDictionaryAsync(p => p.Clave, p => p.Valor);
    }
}