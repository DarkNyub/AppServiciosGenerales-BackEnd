using API.Data;
using API.Features.Usuarios;
using Microsoft.EntityFrameworkCore;

namespace API.Features.Autenticacion;

/// <summary>
/// Gestiona la consulta y actualización de credenciales de usuarios en PostgreSQL.
/// </summary>
/// <remarks>
/// Flujo: Login, refresh-token y actualización de contraseña.
/// Reglas: Compara correos de forma normalizada (case-insensitive) usando consultas parametrizadas de EF Core.
/// </remarks>
public class AutenticacionRepository
{
    private readonly AppDbContext _context;

    public AutenticacionRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task<Usuario?> ObtenerUsuarioPorEmailAsync(string email)
    {
        var emailNormalizado = email.Trim().ToLowerInvariant();
        return await _context.Usuarios
            .FirstOrDefaultAsync(u => u.Email.ToLower() == emailNormalizado);
    }

    public async Task<Usuario?> ObtenerUsuarioPorIdAsync(int id) =>
        await _context.Usuarios.FirstOrDefaultAsync(u => u.Id == id);

    public async Task ActualizarUsuarioAsync(Usuario usuario)
    {
        _context.Usuarios.Update(usuario);
        await _context.SaveChangesAsync();
    }
}