using API.Features.Catalogos;
using API.Features.Citas;
using API.Features.Usuarios;
using Microsoft.EntityFrameworkCore;

namespace API.Data;

/// <summary>
/// Contexto EF Core Code-First contra PostgreSQL en Neon.
/// </summary>
/// <remarks>
/// Flujo: Persistencia transaccional y catálogos dinámicos del Backend Central.
/// Reglas: Desactiva borrados en cascada (Restrict) y configura claves compuestas e índices críticos.
/// </remarks>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // Catálogos
    public DbSet<MedioTransporte> MediosTransporte => Set<MedioTransporte>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Actividad> Actividades => Set<Actividad>();
    public DbSet<MedioPago> MediosPago => Set<MedioPago>();

    // Usuarios
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Operador> Operadores => Set<Operador>();
    public DbSet<OperadorActividad> OperadorActividades => Set<OperadorActividad>();

    // Transaccional
    public DbSet<Cita> Citas => Set<Cita>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Relación muchos-a-muchos Operador <-> Actividad (reemplaza TiposOperador)
        modelBuilder.Entity<OperadorActividad>()
            .HasKey(oa => new { oa.OperadorId, oa.ActividadId });

        modelBuilder.Entity<OperadorActividad>()
            .HasOne(oa => oa.Operador)
            .WithMany(o => o.OperadorActividades)
            .HasForeignKey(oa => oa.OperadorId);

        modelBuilder.Entity<OperadorActividad>()
            .HasOne(oa => oa.Actividad)
            .WithMany(a => a.OperadorActividades)
            .HasForeignKey(oa => oa.ActividadId);

        // Seguridad estructural: evitar borrados en cascada para preservar auditoría e historial
        foreach (var relationship in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            relationship.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}