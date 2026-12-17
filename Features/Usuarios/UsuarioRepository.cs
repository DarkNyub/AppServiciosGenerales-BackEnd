using API.Data;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Usuarios;

/// <summary>
/// Repositorio de persistencia, validaciones referenciales y gestión de estado operativo para Clientes y Operadores.
/// </summary>
/// <remarks>
/// Flujo: Registro de usuarios, consulta de perfil KYC y actualización de disponibilidad/GPS en PostgreSQL.
/// Reglas: Garantiza unicidad de correo, existencia activa de catálogos y consulta de parámetros desde BD.
/// </remarks>
public class UsuarioRepository
{
    private readonly AppDbContext _context;

    public UsuarioRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<bool> ExisteEmailAsync(string email) =>
        await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == email.ToLower());

    public async Task<bool> ExisteMedioTransporteActivoAsync(int medioTransporteId) =>
        await _context.MediosTransporte.AnyAsync(m => m.Id == medioTransporteId && m.Activo);

    public async Task<bool> ExisteMedioPagoActivoAsync(int medioPagoId) =>
        await _context.MediosPago.AnyAsync(m => m.Id == medioPagoId && m.Activo);

    public async Task<List<int>> ObtenerActividadIdsActivasAsync(IEnumerable<int> actividadIds) =>
        await _context.Actividades
            .Where(a => actividadIds.Contains(a.Id) && a.Activo)
            .Select(a => a.Id)
            .ToListAsync();

    public async Task<bool> ExisteCiudadActivaAsync(int ciudadId) =>
        await _context.Ciudades.AnyAsync(c => c.Id == ciudadId && c.Activo && c.Departamento.Activo && c.Pais.Activo);

    public async Task<List<int>> ObtenerCiudadIdsActivasAsync() =>
        await _context.Ciudades
            .Where(c => c.Activo && c.Departamento.Activo && c.Pais.Activo)
            .Select(c => c.Id)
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

    public async Task<Operador?> ObtenerOperadorCompletoPorUsuarioIdAsync(int usuarioId) =>
        await _context.Operadores
            .Include(o => o.Usuario)
            .Include(o => o.Ciudad)
            .Include(o => o.MedioTransporte)
            .Include(o => o.MedioPago)
            .Include(o => o.OperadorActividades)
                .ThenInclude(oa => oa.Actividad)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.UsuarioId == usuarioId);

    public async Task<Operador?> ObtenerOperadorPorUsuarioIdAsync(int usuarioId) =>
        await _context.Operadores
            .FirstOrDefaultAsync(o => o.UsuarioId == usuarioId);

    public async Task<Operador?> ObtenerOperadorPorIdAsync(int operadorId) =>
        await _context.Operadores
            .FirstOrDefaultAsync(o => o.Id == operadorId);

    public async Task CrearClienteAsync(Cliente cliente)
    {
        _context.Clientes.Add(cliente);
        await _context.SaveChangesAsync();
    }

    public async Task CrearOperadorAsync(Operador operador)
    {
        _context.Operadores.Add(operador);
        await _context.SaveChangesAsync();
    }

    public async Task ActualizarOperadorAsync(Operador operador)
    {
        _context.Operadores.Update(operador);
        await _context.SaveChangesAsync();
    }
}