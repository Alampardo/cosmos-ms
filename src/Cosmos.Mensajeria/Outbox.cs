using Microsoft.EntityFrameworkCore;

namespace Cosmos.Mensajeria;

/// <summary>
/// Patrón Transactional Outbox: el evento se guarda en la MISMA transacción que el cambio de negocio
/// (venta emitida, pago confirmado...). Si la transacción se revierte, el evento no existe; si se
/// confirma, el evento se publicará tarde o temprano aunque RabbitMQ esté caído en ese momento.
/// Así nunca queda un pago confirmado sin su evento, ni un evento de algo que no ocurrió.
/// </summary>
public class MensajeSaliente
{
    public long IdMensaje { get; set; }
    public string IdEvento { get; set; } = null!;
    public string Tipo { get; set; } = null!;
    /// <summary>El <see cref="Sobre"/> completo, en JSON.</summary>
    public string Contenido { get; set; } = null!;
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaEnvio { get; set; }
    public int Intentos { get; set; }
    public string? UltimoError { get; set; }
}

public static class OutboxModelo
{
    /// <summary>Mapea <see cref="MensajeSaliente"/> a la tabla mensaje_saliente (ver los scripts de db/).</summary>
    public static ModelBuilder ConfigurarOutbox(this ModelBuilder mb)
    {
        mb.Entity<MensajeSaliente>(e =>
        {
            e.ToTable("mensaje_saliente");
            e.HasKey(x => x.IdMensaje);
            e.Property(x => x.IdMensaje).HasColumnName("id_mensaje");
            e.Property(x => x.IdEvento).HasColumnName("id_evento");
            e.Property(x => x.Tipo).HasColumnName("tipo");
            e.Property(x => x.Contenido).HasColumnName("contenido");
            e.Property(x => x.FechaCreacion).HasColumnName("fecha_creacion");
            e.Property(x => x.FechaEnvio).HasColumnName("fecha_envio");
            e.Property(x => x.Intentos).HasColumnName("intentos");
            e.Property(x => x.UltimoError).HasColumnName("ultimo_error");
        });
        return mb;
    }
}

/// <summary>Registra eventos a publicar dentro de la unidad de trabajo actual.</summary>
public interface IOutbox
{
    /// <summary>Agrega el evento al DbContext (no guarda): se persiste con el próximo SaveChanges,
    /// dentro de la transacción que esté abierta.</summary>
    void Agregar<T>(string tipo, T datos);

    /// <summary>Despierta al publicador. Llamar después del COMMIT (es solo una optimización de latencia).</summary>
    void AvisarPublicador();
}

/// <summary>Señal en memoria entre los servicios de negocio y <see cref="PublicadorOutbox{TContext}"/>.</summary>
public sealed class SenalOutbox
{
    private readonly SemaphoreSlim _senal = new(0, 1);

    public void Avisar()
    {
        try { _senal.Release(); } catch (SemaphoreFullException) { /* ya estaba avisado */ }
    }

    public Task<bool> EsperarAsync(TimeSpan maximo, CancellationToken ct) => _senal.WaitAsync(maximo, ct);
}

public class Outbox<TContext>(TContext db, SenalOutbox senal, Microsoft.Extensions.Options.IOptions<RabbitMqOptions> opciones)
    : IOutbox where TContext : DbContext
{
    public void Agregar<T>(string tipo, T datos)
    {
        var sobre = Sobre.Crear(tipo, opciones.Value.Servicio, datos);
        db.Set<MensajeSaliente>().Add(new MensajeSaliente
        {
            IdEvento = sobre.IdEvento,
            Tipo = tipo,
            Contenido = sobre.Serializar(),
            FechaCreacion = sobre.Fecha
        });
    }

    public void AvisarPublicador() => senal.Avisar();
}
