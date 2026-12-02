namespace Cosmos.Notificaciones.Models;

/// <summary>PENDIENTE: falta entregarlo (nuevo o esperando reintento). OMITIDO: el comprador no dio correo.</summary>
public enum EstadoNotificacion { PENDIENTE, ENVIADO, OMITIDO }

/// <summary>
/// Un correo por evento recibido. Es el registro (historial con su estado) y también la cola de envío:
/// se guarda antes de enviarse, así una caída del servidor de correo no lo pierde.
/// </summary>
public class Notificacion
{
    public int IdNotificacion { get; set; }
    /// <summary>IdEvento del sobre: clave de idempotencia (UNIQUE en la base).</summary>
    public string IdEvento { get; set; } = null!;
    public string TipoEvento { get; set; } = null!;
    public int? IdReserva { get; set; }
    public string? Referencia { get; set; }
    public string? Destinatario { get; set; }
    public string? NombreDestinatario { get; set; }
    public string Asunto { get; set; } = null!;
    public string CuerpoHtml { get; set; } = null!;
    public string CuerpoTexto { get; set; } = null!;
    public EstadoNotificacion Estado { get; set; } = EstadoNotificacion.PENDIENTE;
    public int Intentos { get; set; }
    /// <summary>No se reintenta antes de esta hora (espera creciente). null = cuanto antes.</summary>
    public DateTime? ProximoIntento { get; set; }
    public string? UltimoError { get; set; }
    public DateTime FechaRegistro { get; set; }
    public DateTime? FechaEnvio { get; set; }
    public string? MessageId { get; set; }
}
