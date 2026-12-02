using Cosmos.Mensajeria;
using Cosmos.Notificaciones.DTOs;

namespace Cosmos.Notificaciones.Services.Interfaces;

/// <summary>Registra el correo de un evento (idempotente por IdEvento). No envía: eso lo hace el enviador.</summary>
public interface IRegistroNotificaciones
{
    /// <returns>false si el evento ya se había registrado (repetido): no se genera otro correo.</returns>
    Task<bool> RegistrarAsync(Sobre sobre, int? idReserva, string referencia, string? destinatario, string? nombre, CorreoArmado correo);
}

/// <summary>Entrega los correos pendientes y programa los reintentos.</summary>
public interface IEnvioCorreos
{
    /// <summary>Una vuelta: intenta enviar los pendientes que ya pueden reintentarse. Devuelve cuántos se enviaron.</summary>
    Task<int> ProcesarPendientesAsync(DateTime ahora, CancellationToken ct = default);
}

/// <summary>Un correo listo para el servidor SMTP.</summary>
public record CorreoSaliente(string Para, string? NombrePara, string Asunto, string Html, string Texto, string MessageId);

/// <summary>Entrega por SMTP. Lanza excepción si el servidor no responde o rechaza el correo.</summary>
public interface IEnviadorCorreo
{
    Task EnviarAsync(CorreoSaliente correo, CancellationToken ct);
}

public interface INotificacionService
{
    Task<PaginaDto<NotificacionResumenDto>> ListarAsync(FiltroNotificaciones filtro, Paginacion pagina);
    Task<NotificacionDto> ObtenerAsync(int id);
}
