using API.Features.Catalogos;
using API.Features.Citas;
using API.Features.Pagos;
using API.Features.Usuarios;
using Microsoft.EntityFrameworkCore;

namespace API.Data;

/// <summary>
/// Contexto EF Core Code-First contra PostgreSQL en Neon.
/// </summary>
/// <remarks>
/// Flujo: Persistencia transaccional, catálogos dinámicos, pagos, cartera digital ACID, dispositivos FCM y parámetros operativos.
/// Reglas: Desactiva borrados en cascada (Restrict) y configura claves únicas de negocio, privacidad e idempotencia.
/// </remarks>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // Catálogos Geográficos, Operativos y Parámetros del Sistema
    public DbSet<Pais> Paises => Set<Pais>();
    public DbSet<Departamento> Departamentos => Set<Departamento>();
    public DbSet<Ciudad> Ciudades => Set<Ciudad>();
    public DbSet<MedioTransporte> MediosTransporte => Set<MedioTransporte>();
    public DbSet<Categoria> Categorias => Set<Categoria>();
    public DbSet<Actividad> Actividades => Set<Actividad>();
    public DbSet<TarifaActividadCiudad> TarifasActividadCiudad => Set<TarifaActividadCiudad>();
    public DbSet<CampoActividad> CamposActividad => Set<CampoActividad>();
    public DbSet<MedioPago> MediosPago => Set<MedioPago>();
    public DbSet<ParametroSistema> ParametrosSistema => Set<ParametroSistema>();

    // Usuarios y Dispositivos Push (FCM)
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Operador> Operadores => Set<Operador>();
    public DbSet<OperadorActividad> OperadorActividades => Set<OperadorActividad>();
    public DbSet<DispositivoUsuario> DispositivosUsuarios => Set<DispositivoUsuario>();

    // Transaccional, Pagos y Cartera Digital (Ledger ACID)
    public DbSet<Cita> Citas => Set<Cita>();
    public DbSet<CitaRespuestaCampo> CitaRespuestasCampos => Set<CitaRespuestaCampo>();
    public DbSet<CitaCalificacion> CitaCalificaciones => Set<CitaCalificacion>();
    public DbSet<PagoCita> PagosCitas => Set<PagoCita>();
    public DbSet<MovimientoCartera> MovimientosCartera => Set<MovimientoCartera>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Unicidad de correo electrónico en Usuarios (evita duplicados por concurrencia)
        modelBuilder.Entity<Usuario>()
            .HasIndex(u => u.Email)
            .IsUnique();

        // Token FCM único por dispositivo (reasignable si cambia de sesión)
        modelBuilder.Entity<DispositivoUsuario>()
            .HasIndex(d => d.TokenFcm)
            .IsUnique();

        modelBuilder.Entity<DispositivoUsuario>()
            .HasIndex(d => new { d.UsuarioId, d.Activo });

        // Clave única para parámetros operativos y de UI del sistema
        modelBuilder.Entity<ParametroSistema>()
            .HasIndex(p => p.Clave)
            .IsUnique();

        // Claves naturales geográficas compatibles con ISO y DIVIPOLA (DANE)
        modelBuilder.Entity<Pais>()
            .HasIndex(p => p.Iso2)
            .IsUnique();

        modelBuilder.Entity<Departamento>()
            .HasIndex(d => new { d.PaisId, d.CodigoDane })
            .IsUnique();

        modelBuilder.Entity<Ciudad>()
            .HasIndex(c => new { c.PaisId, c.CodigoDane })
            .IsUnique();

        // Una sola tarifa parametrizada por combinación Actividad + Ciudad
        modelBuilder.Entity<TarifaActividadCiudad>()
            .HasIndex(t => new { t.ActividadId, t.CiudadId })
            .IsUnique();

        // Campos dinámicos únicos por Actividad + Etapa + Clave
        modelBuilder.Entity<CampoActividad>()
            .HasIndex(c => new { c.ActividadId, c.Etapa, c.Clave })
            .IsUnique();

        // Una sola respuesta por campo configurable dentro de cada Cita
        modelBuilder.Entity<CitaRespuestaCampo>()
            .HasIndex(r => new { r.CitaId, r.CampoActividadId })
            .IsUnique();

        // Calificación bidireccional única por autor y cita (Cliente -> Operador y Operador -> Cliente)
        modelBuilder.Entity<CitaCalificacion>()
            .HasIndex(c => new { c.CitaId, c.AutorUsuarioId })
            .IsUnique();

        modelBuilder.Entity<CitaCalificacion>()
            .HasOne(c => c.AutorUsuario)
            .WithMany()
            .HasForeignKey(c => c.AutorUsuarioId);

        modelBuilder.Entity<CitaCalificacion>()
            .HasOne(c => c.EvaluadoUsuario)
            .WithMany()
            .HasForeignKey(c => c.EvaluadoUsuarioId);

        // Idempotencia estricta en Pagos y Ledger de Cartera Digital
        modelBuilder.Entity<PagoCita>()
            .HasIndex(p => p.IdempotencyKey)
            .IsUnique();

        modelBuilder.Entity<PagoCita>()
            .HasIndex(p => p.ReferenciaExterna)
            .IsUnique();

        modelBuilder.Entity<MovimientoCartera>()
            .HasIndex(m => m.ReferenciaIdempotencia)
            .IsUnique();

        // Índice para localizar rápidamente sesiones hermanas en cancelaciones recurrentes
        modelBuilder.Entity<Cita>()
            .HasIndex(c => c.GrupoRecurrenciaId);

        // Relación muchos-a-muchos Operador <-> Actividad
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