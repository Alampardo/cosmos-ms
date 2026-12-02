using Cosmos.Seguridad.Models;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Seguridad.Data;

/// <summary>
/// Mapeo de las entidades al esquema definido en db/db_cosmos_seguridad.sql.
/// La base se crea con ese script (no se usan migraciones).
/// </summary>
public class SeguridadDbContext(DbContextOptions<SeguridadDbContext> options) : DbContext(options)
{
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Rol> Roles => Set<Rol>();
    public DbSet<Permiso> Permisos => Set<Permiso>();
    public DbSet<RolPermiso> RolPermisos => Set<RolPermiso>();
    public DbSet<RolPermisoUsuario> RolPermisoUsuarios => Set<RolPermisoUsuario>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Usuario>(e =>
        {
            e.ToTable("usuario");
            e.HasKey(x => x.IdUsuario);
            e.Property(x => x.IdUsuario).HasColumnName("id_usuario");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(100);
            e.Property(x => x.Apellido).HasColumnName("apellido").HasMaxLength(100);
            e.Property(x => x.Ci).HasColumnName("ci").HasMaxLength(20);
            e.Property(x => x.Sucursal).HasColumnName("sucursal").HasMaxLength(80);
            e.Property(x => x.Email).HasColumnName("email").HasMaxLength(150);
            e.Property(x => x.Username).HasColumnName("username").HasMaxLength(50);
            e.Property(x => x.PasswordHash).HasColumnName("password_hash").HasMaxLength(100);
            e.Property(x => x.Activo).HasColumnName("activo");
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
            e.Property(x => x.UltimoAcceso).HasColumnName("ultimo_acceso");
            e.Property(x => x.IntentosFallidos).HasColumnName("intentos_fallidos");
            e.Property(x => x.BloqueadoHasta).HasColumnName("bloqueado_hasta");
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.Ci).IsUnique();
        });

        mb.Entity<Rol>(e =>
        {
            e.ToTable("rol");
            e.HasKey(x => x.IdRol);
            e.Property(x => x.IdRol).HasColumnName("id_rol");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(50);
            e.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(255);
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasIndex(x => x.Nombre).IsUnique();
        });

        mb.Entity<Permiso>(e =>
        {
            e.ToTable("permiso");
            e.HasKey(x => x.IdPermiso);
            e.Property(x => x.IdPermiso).HasColumnName("id_permiso");
            e.Property(x => x.Codigo).HasColumnName("codigo").HasMaxLength(80);
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(100);
            e.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(255);
            e.HasIndex(x => x.Codigo).IsUnique();
        });

        mb.Entity<RolPermiso>(e =>
        {
            e.ToTable("rol_permiso");
            e.HasKey(x => x.IdRolPermiso);
            e.Property(x => x.IdRolPermiso).HasColumnName("id_rol_permiso");
            e.Property(x => x.IdRol).HasColumnName("id_rol");
            e.Property(x => x.IdPermiso).HasColumnName("id_permiso");
            e.HasIndex(x => new { x.IdRol, x.IdPermiso }).IsUnique();
            e.HasOne(x => x.Rol).WithMany(r => r.RolPermisos)
             .HasForeignKey(x => x.IdRol).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Permiso).WithMany(p => p.RolPermisos)
             .HasForeignKey(x => x.IdPermiso).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<RolPermisoUsuario>(e =>
        {
            e.ToTable("rol_permiso_usuario");
            e.HasKey(x => x.IdRolPermisoUsuario);
            e.Property(x => x.IdRolPermisoUsuario).HasColumnName("id_rol_permiso_usuario");
            e.Property(x => x.IdUsuario).HasColumnName("id_usuario");
            e.Property(x => x.IdRolPermiso).HasColumnName("id_rol_permiso");
            e.Property(x => x.Concedido).HasColumnName("concedido");
            e.Property(x => x.FechaAsignacion).HasColumnName("fecha_asignacion");
            e.Property(x => x.FechaRevocacion).HasColumnName("fecha_revocacion");
            e.HasIndex(x => new { x.IdUsuario, x.IdRolPermiso }).IsUnique();
            e.HasOne(x => x.Usuario).WithMany(u => u.RolPermisoUsuarios)
             .HasForeignKey(x => x.IdUsuario).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.RolPermiso).WithMany(rp => rp.RolPermisoUsuarios)
             .HasForeignKey(x => x.IdRolPermiso).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
