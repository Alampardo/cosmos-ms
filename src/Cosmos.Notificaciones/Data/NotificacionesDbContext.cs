using Cosmos.Notificaciones.Models;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Notificaciones.Data;

/// <summary>Mapeo al esquema de db/db_cosmos_notificaciones.sql (la base se crea con ese script).</summary>
public class NotificacionesDbContext(DbContextOptions<NotificacionesDbContext> options) : DbContext(options)
{
    public DbSet<Notificacion> Notificaciones => Set<Notificacion>();

    protected override void ConfigureConventions(ModelConfigurationBuilder cb) =>
        cb.Properties<EstadoNotificacion>().HaveConversion<string>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.Entity<Notificacion>(e =>
        {
            e.ToTable("notificacion");
            e.HasKey(x => x.IdNotificacion);
            e.Property(x => x.IdNotificacion).HasColumnName("id_notificacion");
            e.Property(x => x.IdEvento).HasColumnName("id_evento");
            e.Property(x => x.TipoEvento).HasColumnName("tipo_evento");
            e.Property(x => x.IdReserva).HasColumnName("id_reserva");
            e.Property(x => x.Referencia).HasColumnName("referencia");
            e.Property(x => x.Destinatario).HasColumnName("destinatario");
            e.Property(x => x.NombreDestinatario).HasColumnName("nombre_destinatario");
            e.Property(x => x.Asunto).HasColumnName("asunto");
            e.Property(x => x.CuerpoHtml).HasColumnName("cuerpo_html");
            e.Property(x => x.CuerpoTexto).HasColumnName("cuerpo_texto");
            e.Property(x => x.Estado).HasColumnName("estado");
            e.Property(x => x.Intentos).HasColumnName("intentos");
            e.Property(x => x.ProximoIntento).HasColumnName("proximo_intento");
            e.Property(x => x.UltimoError).HasColumnName("ultimo_error");
            e.Property(x => x.FechaRegistro).HasColumnName("fecha_registro");
            e.Property(x => x.FechaEnvio).HasColumnName("fecha_envio");
            e.Property(x => x.MessageId).HasColumnName("message_id");
        });
    }
}
