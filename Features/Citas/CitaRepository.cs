using API.Data;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Citas;

/// <summary>
/// Gestiona el acceso a datos de Citas, matching geográfico, bloqueo atómico y respuestas protegidas en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Cotización, solicitud única/recurrente, matching atómico, bandejas, respuestas Ley 1581, cancelación y cierre.
/// Reglas: Ejecuta asignación atómica condicional en BD (ExecuteUpdateAsync) para impedir doble asignación concurrente.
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

    public async Task<Cita?> ObtenerConActividadPorIdAsync(int id) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<Cita?> ObtenerDetallePorIdAsync(int id) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .Include(c => c.Ciudad)
            .Include(c => c.MedioPago)
            .Include(c => c.Cliente)
                .ThenInclude(cl => cl.Usuario)
            .Include(c => c.Operador)
                .ThenInclude(op => op!.Usuario)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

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

    public async Task<List<Cita>> ObtenerCitasPendientesElegiblesAsync(
        int ciudadId,
        List<int> actividadIds,
        bool permiteEquipoPesado) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .Include(c => c.Ciudad)
                .ThenInclude(ci => ci!.Pais)
            .AsNoTracking()
            .Where(c =>
                c.Estado == EstadoCita.Pendiente &&
                c.OperadorId == null &&
                c.CiudadId == ciudadId &&
                actividadIds.Contains(c.ActividadId) &&
                (!c.Actividad.RequiereEquipo || permiteEquipoPesado))
            .OrderBy(c => c.FechaProgramada)
            .ToListAsync();

    public async Task<List<Cita>> ObtenerCitasPorClienteIdAsync(int clienteId) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .Include(c => c.Ciudad)
            .Include(c => c.MedioPago)
            .Include(c => c.Cliente)
                .ThenInclude(cl => cl.Usuario)
            .Include(c => c.Operador)
                .ThenInclude(op => op!.Usuario)
            .AsNoTracking()
            .Where(c => c.ClienteId == clienteId)
            .OrderByDescending(c => c.FechaProgramada)
            .ToListAsync();

    public async Task<List<Cita>> ObtenerCitasPorOperadorIdAsync(int operadorId) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .Include(c => c.Ciudad)
            .Include(c => c.MedioPago)
            .Include(c => c.Cliente)
                .ThenInclude(cl => cl.Usuario)
            .Include(c => c.Operador)
                .ThenInclude(op => op!.Usuario)
            .AsNoTracking()
            .Where(c => c.OperadorId == operadorId)
            .OrderByDescending(c => c.FechaProgramada)
            .ToListAsync();

    /// <summary>
    /// Bloqueo atómico en PostgreSQL: solo asigna si la Cita sigue Pendiente y sin operador.
    /// </summary>
    /// <returns>1 si este operador ganó la asignación; 0 si otro operador la tomó antes o cambió de estado.</returns>
    public async Task<int> AsignarOperadorAtomicamenteAsync(int citaId, int operadorId) =>
        await _context.Citas
            .Where(c => c.Id == citaId && c.Estado == EstadoCita.Pendiente && c.OperadorId == null)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.OperadorId, operadorId)
                .SetProperty(c => c.Estado, EstadoCita.Asignada));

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

    public async Task<Operador?> ObtenerOperadorParaMatchingPorUsuarioIdAsync(int usuarioId) =>
        await _context.Operadores
            .Include(o => o.MedioTransporte)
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