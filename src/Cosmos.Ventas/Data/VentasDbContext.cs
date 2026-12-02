using Cosmos.Mensajeria;
using Cosmos.Ventas.Models;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Ventas.Data;

/// <summary>Mapeo al esquema de db/db_cosmos_ventas.sql (la base se crea con ese script).</summary>
public class VentasDbContext(DbContextOptions<VentasDbContext> options) : DbContext(options)
{
    public DbSet<Viaje> Viajes => Set<Viaje>();
    public DbSet<ViajeAsiento> ViajeAsientos => Set<ViajeAsiento>();
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Pasajero> Pasajeros => Set<Pasajero>();
    public DbSet<Reserva> Reservas => Set<Reserva>();
    public DbSet<ReservaAsiento> ReservaAsientos => Set<ReservaAsiento>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<Boleto> Boletos => Set<Boleto>();

    protected override void ConfigureConventions(ModelConfigurationBuilder cb)
    {
        // Todos los estados se guardan como texto (columnas VARCHAR con CHECK).
        cb.Properties<EstadoViaje>().HaveConversion<string>();
        cb.Properties<EstadoAsiento>().HaveConversion<string>();
        cb.Properties<EstadoReserva>().HaveConversion<string>();
        cb.Properties<EstadoVenta>().HaveConversion<string>();
        cb.Properties<EstadoBoleto>().HaveConversion<string>();
        cb.Properties<OrigenConfirmacion>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Viaje>(e =>
        {
            e.ToTable("viaje");
            e.HasKey(x => x.IdViaje);
            e.Property(x => x.IdViaje).HasColumnName("id_viaje");
            e.Property(x => x.IdHorario).HasColumnName("id_horario");
            e.Property(x => x.IdBus).HasColumnName("id_bus");
            e.Property(x => x.IdRuta).HasColumnName("id_ruta");
            e.Property(x => x.IdCiudadOrigen).HasColumnName("id_ciudad_origen");
            e.Property(x => x.IdCiudadDestino).HasColumnName("id_ciudad_destino");
            e.Property(x => x.IdTipoServicio).HasColumnName("id_tipo_servicio");
            e.Property(x => x.Origen).HasColumnName("origen");
            e.Property(x => x.Destino).HasColumnName("destino");
            e.Property(x => x.TipoServicio).HasColumnName("tipo_servicio");
            e.Property(x => x.BusNumeroInterno).HasColumnName("bus_numero_interno");
            e.Property(x => x.BusPlaca).HasColumnName("bus_placa");
            e.Property(x => x.FechaSalida).HasColumnName("fecha_salida");
            e.Property(x => x.FechaHoraSalida).HasColumnName("fecha_hora_salida");
            e.Property(x => x.FechaHoraLlegada).HasColumnName("fecha_hora_llegada");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.IdUsuarioProgramo).HasColumnName("id_usuario_programo");
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
        });

        mb.Entity<ViajeAsiento>(e =>
        {
            e.ToTable("viaje_asiento");
            e.HasKey(x => x.IdViajeAsiento);
            e.Property(x => x.IdViajeAsiento).HasColumnName("id_viaje_asiento");
            e.Property(x => x.IdViaje).HasColumnName("id_viaje");
            e.Property(x => x.Numero).HasColumnName("numero");
            e.Property(x => x.Piso).HasColumnName("piso");
            e.Property(x => x.Fila).HasColumnName("fila");
            e.Property(x => x.Columna).HasColumnName("columna");
            e.Property(x => x.Ubicacion).HasColumnName("ubicacion");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.HasIndex(x => new { x.IdViaje, x.Numero }).IsUnique();
            e.HasOne(x => x.Viaje).WithMany(v => v.Asientos).HasForeignKey(x => x.IdViaje);
            e.HasOne(x => x.Reserva).WithMany().HasForeignKey(x => x.IdReserva).OnDelete(DeleteBehavior.SetNull);
        });

        mb.Entity<Cliente>(e =>
        {
            e.ToTable("cliente");
            e.HasKey(x => x.IdCliente);
            e.Property(x => x.IdCliente).HasColumnName("id_cliente");
            e.Property(x => x.Documento).HasColumnName("documento");
            e.Property(x => x.Nombres).HasColumnName("nombres");
            e.Property(x => x.Apellidos).HasColumnName("apellidos");
            e.Property(x => x.Telefono).HasColumnName("telefono");
            e.Property(x => x.Email).HasColumnName("email");
            e.Property(x => x.FechaNacimiento).HasColumnName("fecha_nacimiento");
            e.Property(x => x.FechaRegistro).HasColumnName("fecha_registro");
        });

        mb.Entity<Pasajero>(e =>
        {
            e.ToTable("pasajero");
            e.HasKey(x => x.IdPasajero);
            e.Property(x => x.IdPasajero).HasColumnName("id_pasajero");
            e.Property(x => x.Documento).HasColumnName("documento");
            e.Property(x => x.Nombres).HasColumnName("nombres");
            e.Property(x => x.Apellidos).HasColumnName("apellidos");
            e.Property(x => x.FechaNacimiento).HasColumnName("fecha_nacimiento");
            e.Property(x => x.Telefono).HasColumnName("telefono");
        });

        mb.Entity<Reserva>(e =>
        {
            e.ToTable("reserva");
            e.HasKey(x => x.IdReserva);
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.Property(x => x.IdViaje).HasColumnName("id_viaje");
            e.Property(x => x.IdCliente).HasColumnName("id_cliente");
            e.Property(x => x.IdUsuario).HasColumnName("id_usuario");
            e.Property(x => x.Username).HasColumnName("username");
            e.Property(x => x.Sucursal).HasColumnName("sucursal");
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
            e.Property(x => x.ExpiraEn).HasColumnName("expira_en");
            e.Property(x => x.Total).HasColumnName("total").HasPrecision(10, 2);
            e.Property(x => x.Estado).HasColumnName("estado");
            e.HasOne(x => x.Viaje).WithMany().HasForeignKey(x => x.IdViaje);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.IdCliente);
        });

        mb.Entity<ReservaAsiento>(e =>
        {
            e.ToTable("reserva_asiento");
            e.HasKey(x => x.IdReservaAsiento);
            e.Property(x => x.IdReservaAsiento).HasColumnName("id_reserva_asiento");
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.Property(x => x.IdViajeAsiento).HasColumnName("id_viaje_asiento");
            e.Property(x => x.NumeroAsiento).HasColumnName("numero_asiento");
            e.Property(x => x.IdPasajero).HasColumnName("id_pasajero");
            e.Property(x => x.Precio).HasColumnName("precio").HasPrecision(10, 2);
            e.Property(x => x.IdTarifa).HasColumnName("id_tarifa");
            e.HasOne(x => x.Reserva).WithMany(r => r.Detalle).HasForeignKey(x => x.IdReserva);
            e.HasOne(x => x.Pasajero).WithMany().HasForeignKey(x => x.IdPasajero);
        });

        mb.Entity<Venta>(e =>
        {
            e.ToTable("venta");
            e.HasKey(x => x.IdVenta);
            e.Property(x => x.IdVenta).HasColumnName("id_venta");
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.Property(x => x.IdViaje).HasColumnName("id_viaje");
            e.Property(x => x.IdCliente).HasColumnName("id_cliente");
            e.Property(x => x.IdUsuarioVendedor).HasColumnName("id_usuario_vendedor");
            e.Property(x => x.UsernameVendedor).HasColumnName("username_vendedor");
            e.Property(x => x.Sucursal).HasColumnName("sucursal");
            e.Property(x => x.Fecha).HasColumnName("fecha");
            e.Property(x => x.Total).HasColumnName("total").HasPrecision(10, 2);
            e.Property(x => x.OrigenConfirmacion).HasColumnName("origen_confirmacion");
            e.Property(x => x.IdPago).HasColumnName("id_pago");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.HasIndex(x => x.IdReserva).IsUnique();
            e.HasIndex(x => x.IdPago).IsUnique();
            e.HasOne(x => x.Viaje).WithMany().HasForeignKey(x => x.IdViaje);
            e.HasOne(x => x.Cliente).WithMany().HasForeignKey(x => x.IdCliente);
        });

        mb.Entity<Boleto>(e =>
        {
            e.ToTable("boleto");
            e.HasKey(x => x.IdBoleto);
            e.Property(x => x.IdBoleto).HasColumnName("id_boleto");
            e.Property(x => x.Codigo).HasColumnName("codigo");
            e.Property(x => x.IdVenta).HasColumnName("id_venta");
            e.Property(x => x.IdViaje).HasColumnName("id_viaje");
            e.Property(x => x.IdViajeAsiento).HasColumnName("id_viaje_asiento");
            e.Property(x => x.NumeroAsiento).HasColumnName("numero_asiento");
            e.Property(x => x.IdPasajero).HasColumnName("id_pasajero");
            e.Property(x => x.Precio).HasColumnName("precio").HasPrecision(10, 2);
            e.Property(x => x.IdTarifa).HasColumnName("id_tarifa");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.FechaAnulacion).HasColumnName("fecha_anulacion");
            e.Property(x => x.IdUsuarioAnulo).HasColumnName("id_usuario_anulo");
            e.Property(x => x.MotivoAnulacion).HasColumnName("motivo_anulacion");
            e.Property(x => x.FechaReprogramacion).HasColumnName("fecha_reprogramacion");
            e.Property(x => x.IdUsuarioReprogramo).HasColumnName("id_usuario_reprogramo");
            e.Property(x => x.MotivoReprogramacion).HasColumnName("motivo_reprogramacion");
            e.Property(x => x.IdBoletoOrigen).HasColumnName("id_boleto_origen");
            // numero_vigente es una columna generada por el motor: EF no la escribe.
            e.HasOne(x => x.Venta).WithMany(v => v.Boletos).HasForeignKey(x => x.IdVenta);
            e.HasOne(x => x.Pasajero).WithMany().HasForeignKey(x => x.IdPasajero);
            e.HasOne(x => x.ViajeAsiento).WithMany().HasForeignKey(x => x.IdViajeAsiento);
        });

        mb.ConfigurarOutbox(); // mensaje_saliente (Cosmos.Mensajeria)
    }
}
