using API.Data;
using API.Features.Citas;
using API.Features.Usuarios;
using API.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Pagos;

/// <summary>
/// Gestiona la persistencia de PagosCitas y asientos ACID del ledger MovimientosCartera en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Checkout MercadoPago, webhooks, reembolsos y liquidación de cartera digital.
/// Reglas: Soporta consultas idempotentes por ReferenciaExterna / ReferenciaIdempotencia y sumatorias directas en BD.
/// </remarks>
public class PagoRepository
{
    private readonly AppDbContext _context;

    public PagoRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Cita?> ObtenerCitaParaPagoAsync(int citaId) =>
        await _context.Citas
            .Include(c => c.Actividad)
            .Include(c => c.Ciudad)
                .ThenInclude(ci => ci!.Pais)
            .Include(c => c.Cliente)
                .ThenInclude(cl => cl.Usuario)
            .Include(c => c.Operador)
                .ThenInclude(op => op!.Usuario)
            .Include(c => c.Pagos)
            .FirstOrDefaultAsync(c => c.Id == citaId);

    public async Task<PagoCita?> ObtenerPagoPorIdAsync(int pagoId) =>
        await _context.PagosCitas
            .Include(p => p.Cita)
            .FirstOrDefaultAsync(p => p.Id == pagoId);

    public async Task<PagoCita?> ObtenerPagoPorIdempotencyKeyAsync(string idempotencyKey) =>
        await _context.PagosCitas
            .Include(p => p.Cita)
            .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey);

    public async Task<PagoCita?> ObtenerPagoPorReferenciaExternaAsync(string referenciaExterna) =>
        await _context.PagosCitas
            .Include(p => p.Cita)
            .FirstOrDefaultAsync(p => p.ReferenciaExterna == referenciaExterna);

    public async Task<PagoCita?> ObtenerPagoPendientePorCitaIdAsync(int citaId) =>
        await _context.PagosCitas
            .Where(p => p.CitaId == citaId && p.Estado == EstadoPago.Pendiente)
            .OrderByDescending(p => p.FechaCreacionUtc)
            .FirstOrDefaultAsync();

    public async Task<PagoCita?> ObtenerUltimoPagoPorCitaIdAsync(int citaId) =>
        await _context.PagosCitas
            .AsNoTracking()
            .Where(p => p.CitaId == citaId)
            .OrderByDescending(p => p.FechaCreacionUtc)
            .FirstOrDefaultAsync();

    public async Task<PagoCita?> ObtenerPagoAprobadoPorCitaIdAsync(int citaId) =>
        await _context.PagosCitas
            .Include(p => p.Cita)
            .Where(p => p.CitaId == citaId &&
                        (p.Estado == EstadoPago.Aprobado || p.Estado == EstadoPago.ReembolsadoParcial))
            .OrderByDescending(p => p.FechaConfirmacionUtc)
            .FirstOrDefaultAsync();

    public async Task CrearPagoAsync(PagoCita pago)
    {
        _context.PagosCitas.Add(pago);
        await _context.SaveChangesAsync();
    }

    public async Task GuardarCambiosAsync() =>
        await _context.SaveChangesAsync();

    // --- CARTERA DIGITAL (LEDGER ACID) ---
    public async Task<bool> ExisteMovimientoPorReferenciaAsync(string referenciaIdempotencia) =>
        await _context.MovimientosCartera.AnyAsync(m => m.ReferenciaIdempotencia == referenciaIdempotencia);

    public async Task CrearMovimientoCarteraAsync(MovimientoCartera movimiento)
    {
        _context.MovimientosCartera.Add(movimiento);
        await _context.SaveChangesAsync();
    }

    public async Task<Operador?> ObtenerOperadorParaCarteraAsync(int usuarioId) =>
        await _context.Operadores
            .Include(o => o.MedioPago)
            .Include(o => o.Ciudad)
                .ThenInclude(c => c!.Pais)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.UsuarioId == usuarioId);

    public async Task<List<MovimientoCartera>> ObtenerMovimientosPorOperadorAsync(int operadorId, int limite = 50) =>
        await _context.MovimientosCartera
            .AsNoTracking()
            .Where(m => m.OperadorId == operadorId)
            .OrderByDescending(m => m.FechaRegistroUtc)
            .ThenByDescending(m => m.Id)
            .Take(limite)
            .ToListAsync();

    public async Task<(int SaldoDisponible, int TotalGanado, int TotalComisiones, int CantidadServicios)> ObtenerTotalesCarteraAsync(int operadorId)
    {
        var saldo = await _context.MovimientosCartera
            .Where(m => m.OperadorId == operadorId)
            .SumAsync(m => (int?)m.MontoNeto) ?? 0;

        var abonos = await _context.MovimientosCartera
            .Where(m => m.OperadorId == operadorId && m.TipoMovimiento == TipoMovimientoCartera.AbonoServicio)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TotalGanado = g.Sum(x => x.MontoNeto),
                TotalComisiones = g.Sum(x => x.ComisionPlataforma),
                Cantidad = g.Count()
            })
            .FirstOrDefaultAsync();

        return (saldo, abonos?.TotalGanado ?? 0, abonos?.TotalComisiones ?? 0, abonos?.Cantidad ?? 0);
    }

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