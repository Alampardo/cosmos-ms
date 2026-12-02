using Cosmos.Mensajeria;
using Cosmos.Notificaciones.DTOs;
using Cosmos.Notificaciones.Exceptions;
using Cosmos.Notificaciones.Models;
using Cosmos.Notificaciones.Repositories.Interfaces;
using Cosmos.Notificaciones.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Cosmos.Notificaciones.Services;

/// <summary>
/// Idempotencia: el correo se registra con el IdEvento del sobre, que es UNIQUE en la base. Si RabbitMQ
/// entrega el mismo evento otra vez (reintento, reconexión, publicación repetida), el INSERT choca y no se
/// genera un segundo correo. El envío va aparte (enviador), así el mensaje de RabbitMQ se confirma apenas
/// el correo queda guardado, aunque el servidor de correo esté caído.
/// </summary>
public class RegistroNotificaciones(
    INotificacionRepository repo, SenalEnvio senal, ILogger<RegistroNotificaciones> logger) : IRegistroNotificaciones
{
    public async Task<bool> RegistrarAsync(Sobre sobre, int? idReserva, string referencia, string? destinatario, string? nombre, CorreoArmado correo)
    {
        var para = string.IsNullOrWhiteSpace(destinatario) ? null : destinatario.Trim().ToLowerInvariant();
        var n = new Notificacion
        {
            IdEvento = sobre.IdEvento,
            TipoEvento = sobre.Tipo,
            IdReserva = idReserva,
            Referencia = referencia,
            Destinatario = para,
            NombreDestinatario = nombre?.Trim(),
            Asunto = Recortar(correo.Asunto, 200),
            CuerpoHtml = correo.Html,
            CuerpoTexto = correo.Texto,
            // Sin correo del comprador no hay a quién escribir: queda en el historial como OMITIDO.
            Estado = para is null ? EstadoNotificacion.OMITIDO : EstadoNotificacion.PENDIENTE,
            UltimoError = para is null ? "El comprador no dio correo electrónico." : null,
            FechaRegistro = DateTime.Now
        };

        if (!await repo.AgregarSiEsNuevaAsync(n))
        {
            logger.LogInformation("Evento {Tipo} {IdEvento} repetido: ya tiene su correo registrado, no se envía otro.", sobre.Tipo, sobre.IdEvento);
            return false;
        }
        logger.LogInformation("Correo {Id} registrado ({Estado}) para {Para}: {Asunto}", n.IdNotificacion, n.Estado, para ?? "-", n.Asunto);
        if (n.Estado == EstadoNotificacion.PENDIENTE) senal.Avisar();
        return true;
    }

    internal static string Recortar(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}

/// <summary>
/// Envía los pendientes. Si el servidor de correo no responde, el correo sigue PENDIENTE con
/// intentos + 1 y no se reintenta hasta proximo_intento = ahora + base · 2^(intentos-1) (con tope).
/// Nunca se descarta: se reintenta hasta que el servidor lo acepte.
/// </summary>
public class EnvioCorreos(
    INotificacionRepository repo, IEnviadorCorreo enviador, IOptions<CorreoOptions> opciones, ILogger<EnvioCorreos> logger) : IEnvioCorreos
{
    private const int Lote = 20;

    public async Task<int> ProcesarPendientesAsync(DateTime ahora, CancellationToken ct = default)
    {
        var enviados = 0;
        foreach (var n in await repo.PendientesAsync(ahora, Lote))
        {
            ct.ThrowIfCancellationRequested();
            n.MessageId ??= $"{n.IdEvento}@correotecnoweb.com";   // estable: el mismo en cada reintento
            try
            {
                await enviador.EnviarAsync(new CorreoSaliente(n.Destinatario!, n.NombreDestinatario, n.Asunto, n.CuerpoHtml, n.CuerpoTexto, n.MessageId), ct);
                n.Estado = EstadoNotificacion.ENVIADO;
                n.Intentos++;
                n.FechaEnvio = DateTime.Now;
                n.ProximoIntento = null;
                n.UltimoError = null;
                enviados++;
                logger.LogInformation("Correo {Id} enviado a {Para} (intento {Intento}).", n.IdNotificacion, n.Destinatario, n.Intentos);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                n.Intentos++;
                var espera = opciones.Value.EsperaTras(n.Intentos);
                n.ProximoIntento = ahora + espera;
                n.UltimoError = RegistroNotificaciones.Recortar($"{ex.GetType().Name}: {ex.Message}", 500);
                logger.LogWarning("No se pudo enviar el correo {Id} a {Para} (intento {Intento}): {Error}. Reintento en {Espera} s.",
                    n.IdNotificacion, n.Destinatario, n.Intentos, ex.Message, (int)espera.TotalSeconds);
            }
            // Se guarda uno por uno: si el proceso muere a mitad del lote, lo ya enviado queda ENVIADO.
            await repo.GuardarCambiosAsync();
        }
        return enviados;
    }
}

/// <summary>Bucle del enviador: una vuelta cada IntervaloSegundos o en cuanto se registra un correo nuevo.</summary>
public class EnvioCorreosWorker(
    IServiceScopeFactory scopes, SenalEnvio senal, IOptions<CorreoOptions> opciones, ILogger<EnvioCorreosWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Max(1, opciones.Value.IntervaloSegundos));
        while (!ct.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IEnvioCorreos>().ProcesarPendientesAsync(DateTime.Now, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Base caída, por ejemplo: los correos siguen guardados; se reintenta en la próxima vuelta.
                logger.LogWarning("Enviador de correos: {Error}", ex.Message);
            }

            try { await senal.EsperarAsync(intervalo, ct); }
            catch (OperationCanceledException) { break; }
        }
    }
}

public class NotificacionService(INotificacionRepository repo) : INotificacionService
{
    public async Task<PaginaDto<NotificacionResumenDto>> ListarAsync(FiltroNotificaciones filtro, Paginacion pagina)
    {
        if (filtro.Desde is { } d && filtro.Hasta is { } h && d > h)
            throw new BadRequestException("La fecha 'desde' no puede ser posterior a 'hasta'.");
        var (items, total) = await repo.ListarAsync(filtro, pagina);
        return new PaginaDto<NotificacionResumenDto>(items.Select(n => n.ToResumenDto()).ToList(), total, pagina.Pagina, pagina.Tamano);
    }

    public async Task<NotificacionDto> ObtenerAsync(int id) =>
        (await repo.ObtenerAsync(id) ?? throw new NotFoundException($"No existe la notificación {id}.")).ToDto();
}
