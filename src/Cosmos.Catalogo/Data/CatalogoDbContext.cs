using Cosmos.Catalogo.Models;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Catalogo.Data;

/// <summary>
/// Mapeo al esquema de db/db_cosmos_catalogo.sql (la base se crea con ese script).
/// Las FK entre tablas del catálogo son RESTRICT, salvo bus → plano → asiento (cascada).
/// </summary>
public class CatalogoDbContext(DbContextOptions<CatalogoDbContext> options) : DbContext(options)
{
    public DbSet<Departamento> Departamentos => Set<Departamento>();
    public DbSet<Ciudad> Ciudades => Set<Ciudad>();
    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<Ruta> Rutas => Set<Ruta>();
    public DbSet<RutaParada> Paradas => Set<RutaParada>();
    public DbSet<Horario> Horarios => Set<Horario>();
    public DbSet<TipoServicio> TiposServicio => Set<TipoServicio>();
    public DbSet<Tarifa> Tarifas => Set<Tarifa>();
    public DbSet<Bus> Buses => Set<Bus>();
    public DbSet<PlanoAsientos> Planos => Set<PlanoAsientos>();
    public DbSet<Asiento> Asientos => Set<Asiento>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Departamento>(e =>
        {
            e.ToTable("departamento");
            e.HasKey(x => x.IdDepartamento);
            e.Property(x => x.IdDepartamento).HasColumnName("id_departamento");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(50);
        });

        mb.Entity<Ciudad>(e =>
        {
            e.ToTable("ciudad");
            e.HasKey(x => x.IdCiudad);
            e.Property(x => x.IdCiudad).HasColumnName("id_ciudad");
            e.Property(x => x.IdDepartamento).HasColumnName("id_departamento");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(80);
            e.HasOne(x => x.Departamento).WithMany(d => d.Ciudades)
             .HasForeignKey(x => x.IdDepartamento).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Sucursal>(e =>
        {
            e.ToTable("sucursal");
            e.HasKey(x => x.IdSucursal);
            e.Property(x => x.IdSucursal).HasColumnName("id_sucursal");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(80);
            e.Property(x => x.IdCiudad).HasColumnName("id_ciudad");
            e.Property(x => x.Direccion).HasColumnName("direccion").HasMaxLength(150);
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasOne(x => x.Ciudad).WithMany()
             .HasForeignKey(x => x.IdCiudad).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<RutaParada>(e =>
        {
            e.ToTable("ruta_parada");
            e.HasKey(x => x.IdRutaParada);
            e.Property(x => x.IdRutaParada).HasColumnName("id_ruta_parada");
            e.Property(x => x.IdRuta).HasColumnName("id_ruta");
            e.Property(x => x.Orden).HasColumnName("orden");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(80);
            e.Property(x => x.MinutosDesdeOrigen).HasColumnName("minutos_desde_origen");
            // Declarados para que EF borre las paradas viejas antes de insertar las nuevas al reordenarlas.
            e.HasIndex(x => new { x.IdRuta, x.Orden }).IsUnique();
            e.HasIndex(x => new { x.IdRuta, x.Nombre }).IsUnique();
        });

        mb.Entity<Ruta>(e =>
        {
            e.ToTable("ruta");
            e.HasKey(x => x.IdRuta);
            e.Property(x => x.IdRuta).HasColumnName("id_ruta");
            e.Property(x => x.IdCiudadOrigen).HasColumnName("id_ciudad_origen");
            e.Property(x => x.IdCiudadDestino).HasColumnName("id_ciudad_destino");
            e.Property(x => x.DistanciaKm).HasColumnName("distancia_km").HasPrecision(7, 1);
            e.Property(x => x.TiempoEstimadoMin).HasColumnName("tiempo_estimado_min");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasOne(x => x.CiudadOrigen).WithMany()
             .HasForeignKey(x => x.IdCiudadOrigen).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CiudadDestino).WithMany()
             .HasForeignKey(x => x.IdCiudadDestino).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Paradas).WithOne()
             .HasForeignKey(p => p.IdRuta).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Horario>(e =>
        {
            e.ToTable("horario");
            e.HasKey(x => x.IdHorario);
            e.Property(x => x.IdHorario).HasColumnName("id_horario");
            e.Property(x => x.IdRuta).HasColumnName("id_ruta");
            e.Property(x => x.HoraSalida).HasColumnName("hora_salida");
            e.Property(x => x.HoraLlegada).HasColumnName("hora_llegada");
            e.Property(x => x.Lunes).HasColumnName("lunes");
            e.Property(x => x.Martes).HasColumnName("martes");
            e.Property(x => x.Miercoles).HasColumnName("miercoles");
            e.Property(x => x.Jueves).HasColumnName("jueves");
            e.Property(x => x.Viernes).HasColumnName("viernes");
            e.Property(x => x.Sabado).HasColumnName("sabado");
            e.Property(x => x.Domingo).HasColumnName("domingo");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasOne(x => x.Ruta).WithMany(r => r.Horarios)
             .HasForeignKey(x => x.IdRuta).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<TipoServicio>(e =>
        {
            e.ToTable("tipo_servicio");
            e.HasKey(x => x.IdTipoServicio);
            e.Property(x => x.IdTipoServicio).HasColumnName("id_tipo_servicio");
            e.Property(x => x.Nombre).HasColumnName("nombre").HasMaxLength(30);
            e.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(255);
        });

        mb.Entity<Tarifa>(e =>
        {
            e.ToTable("tarifa");
            e.HasKey(x => x.IdTarifa);
            e.Property(x => x.IdTarifa).HasColumnName("id_tarifa");
            e.Property(x => x.IdRuta).HasColumnName("id_ruta");
            e.Property(x => x.IdTipoServicio).HasColumnName("id_tipo_servicio");
            e.Property(x => x.Precio).HasColumnName("precio").HasPrecision(10, 2);
            e.Property(x => x.VigenteDesde).HasColumnName("vigente_desde");
            e.Property(x => x.VigenteHasta).HasColumnName("vigente_hasta");
            e.HasOne(x => x.Ruta).WithMany(r => r.Tarifas)
             .HasForeignKey(x => x.IdRuta).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.TipoServicio).WithMany()
             .HasForeignKey(x => x.IdTipoServicio).OnDelete(DeleteBehavior.Restrict);
        });

        mb.Entity<Bus>(e =>
        {
            e.ToTable("bus");
            e.HasKey(x => x.IdBus);
            e.Property(x => x.IdBus).HasColumnName("id_bus");
            e.Property(x => x.NumeroInterno).HasColumnName("numero_interno").HasMaxLength(10);
            e.Property(x => x.Placa).HasColumnName("placa").HasMaxLength(10);
            e.Property(x => x.Marca).HasColumnName("marca").HasMaxLength(50);
            e.Property(x => x.Modelo).HasColumnName("modelo").HasMaxLength(80);
            e.Property(x => x.Anio).HasColumnName("anio");
            e.Property(x => x.IdTipoServicio).HasColumnName("id_tipo_servicio");
            e.Property(x => x.Activo).HasColumnName("activo");
            e.HasOne(x => x.TipoServicio).WithMany()
             .HasForeignKey(x => x.IdTipoServicio).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Plano).WithOne(p => p.Bus)
             .HasForeignKey<PlanoAsientos>(p => p.IdBus).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<PlanoAsientos>(e =>
        {
            e.ToTable("plano_asientos");
            e.HasKey(x => x.IdPlanoAsientos);
            e.Property(x => x.IdPlanoAsientos).HasColumnName("id_plano_asientos");
            e.Property(x => x.IdBus).HasColumnName("id_bus");
            e.Property(x => x.Descripcion).HasColumnName("descripcion").HasMaxLength(100);
            e.Property(x => x.CantidadPisos).HasColumnName("cantidad_pisos");
        });

        mb.Entity<Asiento>(e =>
        {
            e.ToTable("asiento");
            e.HasKey(x => x.IdAsiento);
            e.Property(x => x.IdAsiento).HasColumnName("id_asiento");
            e.Property(x => x.IdPlanoAsientos).HasColumnName("id_plano_asientos");
            e.Property(x => x.Numero).HasColumnName("numero");
            e.Property(x => x.Piso).HasColumnName("piso");
            e.Property(x => x.Fila).HasColumnName("fila");
            e.Property(x => x.Columna).HasColumnName("columna");
            e.Property(x => x.Ubicacion).HasColumnName("ubicacion").HasConversion<string>().HasMaxLength(10);
            // Declarados para que EF ejecute primero los DELETE y luego los INSERT
            // cuando un plano reasigna una posición o un número en la misma operación.
            e.HasIndex(x => new { x.IdPlanoAsientos, x.Numero }).IsUnique();
            e.HasIndex(x => new { x.IdPlanoAsientos, x.Piso, x.Fila, x.Columna }).IsUnique();
            e.HasOne(x => x.Plano).WithMany(p => p.Asientos)
             .HasForeignKey(x => x.IdPlanoAsientos).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
