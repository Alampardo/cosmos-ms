using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Cosmos.Mensajeria;

/// <summary>
/// Lee mensaje_saliente en orden y publica cada evento en cosmos.eventos como mensaje persistente,
/// esperando la confirmación del broker (publisher confirms) antes de marcarlo enviado.
/// Si se cae entre publicar y marcar, el evento se publica dos veces: entrega "al menos una vez",
/// y por eso todos los consumidores son idempotentes.
/// </summary>
public class PublicadorOutbox<TContext>(
    IServiceScopeFactory scopes,
    ConexionRabbitMq conexion,
    SenalOutbox senal,
    IOptions<RabbitMqOptions> opciones,
    ILogger<PublicadorOutbox<TContext>> logger) : BackgroundService where TContext : DbContext
{
    private IChannel? _canal;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var intervalo = TimeSpan.FromMilliseconds(Math.Max(200, opciones.Value.IntervaloOutboxMs));
        var espera = intervalo;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await senal.EsperarAsync(espera, ct);
                await PublicarPendientesAsync(ct);
                espera = intervalo;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("No se pudieron publicar eventos pendientes ({Error}); se reintenta.", ex.Message);
                await CerrarCanal();
                espera = TimeSpan.FromSeconds(5); // broker caído: no insistir cada segundo
            }
        }
        await CerrarCanal();
    }

    private async Task PublicarPendientesAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        var pendientes = await db.Set<MensajeSaliente>()
            .Where(m => m.FechaEnvio == null)
            .OrderBy(m => m.IdMensaje)
            .Take(100)
            .ToListAsync(ct);
        if (pendientes.Count == 0) return;

        _canal ??= await (await conexion.ObtenerAsync(ct)).CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true), ct);

        foreach (var m in pendientes)
        {
            var props = new BasicProperties
            {
                Persistent = true,               // sobrevive a un reinicio del broker (colas durables)
                MessageId = m.IdEvento,
                Type = m.Tipo,
                AppId = opciones.Value.Servicio,
                ContentType = "application/json",
                Timestamp = new AmqpTimestamp(new DateTimeOffset(m.FechaCreacion).ToUnixTimeSeconds())
            };
            try
            {
                // mandatory: si ninguna cola lo recibiría, el broker lo devuelve y aquí se lanza
                // PublishException; el mensaje queda pendiente en vez de perderse en silencio.
                await _canal.BasicPublishAsync(Eventos.Exchange, m.Tipo, mandatory: true, basicProperties: props,
                    body: Encoding.UTF8.GetBytes(m.Contenido), cancellationToken: ct);
                m.FechaEnvio = DateTime.Now;
                m.Intentos++;
                m.UltimoError = null;
                logger.LogInformation("Evento publicado: {Tipo} {IdEvento}", m.Tipo, m.IdEvento);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                m.Intentos++;
                m.UltimoError = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                await db.SaveChangesAsync(CancellationToken.None);
                throw; // se respeta el orden: no se publica el siguiente sin el anterior
            }
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    private async Task CerrarCanal()
    {
        if (_canal is null) return;
        try { await _canal.DisposeAsync(); } catch { /* canal ya cerrado */ }
        _canal = null;
    }
}
