using API.Data;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Usuarios;

/// <summary>
/// Repositorio de persistencia y validaciones referenciales para Clientes y Operadores.
/// </summary>
/// <remarks>
/// Flujo: Registro de usuarios y verificación de catálogos asociados en PostgreSQL.
/// Reglas: Garantiza unicidad de correo y existencia activa de catálogos antes de insertar.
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
}