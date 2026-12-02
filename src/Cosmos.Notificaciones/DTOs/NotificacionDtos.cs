using Cosmos.Notificaciones.Models;

namespace Cosmos.Notificaciones.DTOs;

/// <summary>Una notificación del historial (sin el cuerpo: se pide aparte con GET /{id}).</summary>
public record NotificacionResumenDto(
    int IdNotificacion, string IdEvento, string TipoEvento, int? IdReserva, string? Referencia,
    string? Destinatario, string Asunto, EstadoNotificacion Estado, int Intentos,
    DateTime? ProximoIntento, string? UltimoError, DateTime FechaRegistro, DateTime? FechaEnvio);

public record NotificacionDto(
    int IdNotificacion, string IdEvento, string TipoEvento, int? IdReserva, string? Referencia,
    string? Destinatario, string? NombreDestinatario, string Asunto, EstadoNotificacion Estado, int Intentos,
    DateTime? ProximoIntento, string? UltimoError, DateTime FechaRegistro, DateTime? FechaEnvio, string? MessageId,
    string CuerpoTexto, string CuerpoHtml);

public record FiltroNotificaciones(
    EstadoNotificacion? Estado, string? Tipo, int? IdReserva, string? Destinatario, DateOnly? Desde, DateOnly? Hasta);

public record PaginaDto<T>(IReadOnlyList<T> Items, int Total, int Pagina, int Tamano)
{
    public int Paginas => Tamano == 0 ? 0 : (int)Math.Ceiling(Total / (double)Tamano);
}

/// <summary>Igual que en los demás servicios: página desde 1, tamaño entre 1 y 100.</summary>
public record Paginacion(int Pagina, int Tamano)
{
    public const int TamanoMaximo = 100;
    public static Paginacion Crear(int? pagina, int? tamano) =>
        new(Math.Max(1, pagina ?? 1), Math.Clamp(tamano ?? 10, 1, TamanoMaximo));
    public int Saltar => (Pagina - 1) * Tamano;
}

public static class Mapeos
{
    public static NotificacionResumenDto ToResumenDto(this Notificacion n) => new(
        n.IdNotificacion, n.IdEvento, n.TipoEvento, n.IdReserva, n.Referencia, n.Destinatario, n.Asunto, n.Estado,
        n.Intentos, n.ProximoIntento, n.UltimoError, n.FechaRegistro, n.FechaEnvio);

    public static NotificacionDto ToDto(this Notificacion n) => new(
        n.IdNotificacion, n.IdEvento, n.TipoEvento, n.IdReserva, n.Referencia, n.Destinatario, n.NombreDestinatario,
        n.Asunto, n.Estado, n.Intentos, n.ProximoIntento, n.UltimoError, n.FechaRegistro, n.FechaEnvio, n.MessageId,
        n.CuerpoTexto, n.CuerpoHtml);
}
