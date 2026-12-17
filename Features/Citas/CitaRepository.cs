using API.Data;
using API.Features.Catalogos;
using API.Features.Usuarios;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Citas;

/// <summary>
/// Gestiona el acceso a datos de Citas, matching geográfico, bloqueo atómico, expiración UTC, cierres y calificaciones.
/// </summary>
/// <remarks>
/// Flujo: Ciclo de vida completo de una Cita en PostgreSQL.
/// Reglas: Ejecuta asignación y expiración de ventana de llegada de forma atómica condicional (ExecuteUpdateAsync).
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

    public async Task<Cita?> ObtenerConMonedaPorIdAsync(int id) =>
        await _context.Citas
            .Include(c => c.Ciudad)
                .ThenInclude(ci => ci!.Pais)
            .FirstOrDefaultAsync(c => c.Id == id);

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
            .Include(c => c.Calificaciones)
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id);

    public async Task<Cita?> ObtenerParaCalificacionPorIdAsync(int id) =>
        await _context.Citas
            .Include(c => c.Cliente)
            .Include(c => c.Operador)
            .Include(c => c.Calificaciones)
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
        bool permiteEquipoPesado,
        bool soloPagadas) =>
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
                (!c.Actividad.RequiereEquipo || permiteEquipoPesado) &&
                (!soloPagadas || c.PagoConfirmado))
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
            .Include(c => c.Calificaciones)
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
            .Include(c => c.Calificaciones)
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

    /// <summary>
    /// Cancela atómicamente una Cita en estado EnSitio cuando venció su ventana UTC de confirmación.
    /// </summary>
    /// <returns>1 si se aplicó la cancelación por vencimiento; 0 si ya había cambiado de estado.</returns>
    public async Task<int> ExpirarConfirmacionLlegadaAtomicamenteAsync(
        int citaId,
        int montoPenalizacion,
        int montoReembolso) =>
        await _context.Citas
            .Where(c => c.Id == citaId && c.Estado == EstadoCita.EnSitio)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.Estado, EstadoCita.Cancelada)
                .SetProperty(c => c.MotivoCancelacion, "NO_CONFIRMACION_LLEGADA")
                .SetProperty(c => c.TieneDiscrepanciaHorario, true)
                .SetProperty(c => c.MontoPenalizacion, montoPenalizacion)
                .SetProperty(c => c.MontoReembolso, montoReembolso));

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

    public async Task FinalizarConRespuestasAsync(Cita cita, List<CitaRespuestaCampo> respuestasCierre)
    {
        if (respuestasCierre.Count > 0)
            _context.CitaRespuestasCampos.AddRange(respuestasCierre);

        _context.Citas.Update(cita);
        await _context.SaveChangesAsync();
    }

    public async Task CrearCalificacionAsync(CitaCalificacion calificacion)
    {
        _context.CitaCalificaciones.Add(calificacion);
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
    /// Obtiene el UsuarioId del cliente dueño de una Cita para notificaciones push sin cargar entidades extra.
    /// </summary>
    public async Task<int?> ObtenerUsuarioIdClientePorClienteIdAsync(int clienteId) =>
        await _context.Clientes
            .AsNoTracking()
            .Where(c => c.Id == clienteId)
            .Select(c => (int?)c.UsuarioId)
            .FirstOrDefaultAsync();

    /// <summary>
    /// Obtiene operadores conectados con KYC aprobado, ciudad, actividad y movilidad compatibles para notificar oferta.
    /// </summary>
    public async Task<List<Operador>> ObtenerOperadoresCandidatosParaPushAsync(
        int ciudadId,
        int actividadId,
        bool requiereEquipo) =>
        await _context.Operadores
            .AsNoTracking()
            .Where(o =>
                o.Disponible &&
                o.KycIdentidadAprobado &&
                o.KycAntecedentesAprobado &&
                o.CuentaPagoValidada &&
                o.CiudadId == ciudadId &&
                o.LatitudActual.HasValue &&
                o.LongitudActual.HasValue &&
                o.OperadorActividades.Any(oa => oa.ActividadId == actividadId && oa.Activo) &&
                (!requiereEquipo || o.MedioTransporte.PermiteEquipoPesado))
            .ToListAsync();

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