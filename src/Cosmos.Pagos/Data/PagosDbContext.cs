using Cosmos.Mensajeria;
using Cosmos.Pagos.Models;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Pagos.Data;

/// <summary>Mapeo al esquema de db/db_cosmos_pagos.sql (la base se crea con ese script).</summary>
public class PagosDbContext(DbContextOptions<PagosDbContext> options) : DbContext(options)
{
    public DbSet<Pago> Pagos => Set<Pago>();
    public DbSet<Devolucion> Devoluciones => Set<Devolucion>();
    public DbSet<TransaccionSimulada> TransaccionesSimuladas => Set<TransaccionSimulada>();

    protected override void ConfigureConventions(ModelConfigurationBuilder cb)
    {
        cb.Properties<EstadoPago>().HaveConversion<string>();
        cb.Properties<MotivoDevolucion>().HaveConversion<string>();
        cb.Properties<EstadoDevolucion>().HaveConversion<string>();
    }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Pago>(e =>
        {
            e.ToTable("pago");
            e.HasKey(x => x.IdPago);
            e.Property(x => x.IdPago).HasColumnName("id_pago");
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.Property(x => x.IdUsuario).HasColumnName("id_usuario");
            e.Property(x => x.Username).HasColumnName("username");
            e.Property(x => x.Monto).HasColumnName("monto").HasPrecision(10, 2);
            e.Property(x => x.Moneda).HasColumnName("moneda");
            e.Property(x => x.Pasarela).HasColumnName("pasarela");
            e.Property(x => x.Identificador).HasColumnName("identificador");
            e.Property(x => x.IdTransaccion).HasColumnName("id_transaccion");
            e.Property(x => x.CodigoRecaudacion).HasColumnName("codigo_recaudacion");
            e.Property(x => x.UrlPasarela).HasColumnName("url_pasarela");
            e.Property(x => x.Qr).HasColumnName("qr");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.MontoAcreditado).HasColumnName("monto_acreditado").HasPrecision(10, 2);
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
            e.Property(x => x.FechaExpiracion).HasColumnName("fecha_expiracion");
            e.Property(x => x.FechaAcreditacion).HasColumnName("fecha_acreditacion");
            e.Property(x => x.EmailCliente).HasColumnName("email_cliente");
            e.Property(x => x.NombreCliente).HasColumnName("nombre_cliente");
            // reserva_activa es una columna generada por el motor: EF no la escribe.
            e.HasIndex(x => x.Identificador).IsUnique();
            e.Ignore(x => x.EsperaPasarela);
        });

        mb.Entity<Devolucion>(e =>
        {
            e.ToTable("devolucion");
            e.HasKey(x => x.IdDevolucion);
            e.Property(x => x.IdDevolucion).HasColumnName("id_devolucion");
            e.Property(x => x.IdPago).HasColumnName("id_pago");
            e.Property(x => x.Monto).HasColumnName("monto").HasPrecision(10, 2);
            e.Property(x => x.Motivo).HasColumnName("motivo");
            e.Property(x => x.Detalle).HasColumnName("detalle");
            e.Property(x => x.Clave).HasColumnName("clave");
            e.Property(x => x.IdEvento).HasColumnName("id_evento");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.FechaRegistro).HasColumnName("fecha_registro");
            e.Property(x => x.FechaProceso).HasColumnName("fecha_proceso");
            e.Property(x => x.IdUsuarioProceso).HasColumnName("id_usuario_proceso");
            e.HasIndex(x => x.Clave).IsUnique();
            e.HasOne(x => x.Pago).WithMany(p => p.Devoluciones).HasForeignKey(x => x.IdPago);
        });

        mb.Entity<TransaccionSimulada>(e =>
        {
            e.ToTable("pasarela_simulada_transaccion");
            e.HasKey(x => x.IdTransaccion);
            e.Property(x => x.IdTransaccion).HasColumnName("id_transaccion");
            e.Property(x => x.Identificador).HasColumnName("identificador");
            e.Property(x => x.Descripcion).HasColumnName("descripcion");
            e.Property(x => x.Monto).HasColumnName("monto").HasPrecision(10, 2);
            e.Property(x => x.Moneda).HasColumnName("moneda");
            e.Property(x => x.CallbackUrl).HasColumnName("callback_url");
            e.Property(x => x.UrlRetorno).HasColumnName("url_retorno");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.MontoPagado).HasColumnName("monto_pagado").HasPrecision(10, 2);
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
            e.Property(x => x.FechaResolucion).HasColumnName("fecha_resolucion");
        });

        mb.ConfigurarOutbox(); // mensaje_saliente (Cosmos.Mensajeria)
    }
}
