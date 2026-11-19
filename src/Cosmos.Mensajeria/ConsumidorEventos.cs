using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Cosmos.Mensajeria;

/// <summary>Procesa un tipo de evento. Debe ser idempotente: el mismo evento puede llegar más de una vez.</summary>
public interface IManejadorEvento
{
    string Tipo { get; }
    Task ManejarAsync(Sobre sobre, CancellationToken ct);
}

/// <summary>Base con los datos del evento ya deserializados.</summary>
public abstract class ManejadorEvento<T> : IManejadorEvento
{
    public abstract string Tipo { get; }
    public Task ManejarAsync(Sobre sobre, CancellationToken ct) => ManejarAsync(sobre.DatosComo<T>(), sobre, ct);
    protected abstract Task ManejarAsync(T datos, Sobre sobre, CancellationToken ct);
}

/// <summary>
/// Consume la cola durable del servicio con confirmación manual (ack). El ack se envía DESPUÉS de
/// procesar: si el proceso muere a mitad, RabbitMQ vuelve a entregar el mensaje. Si el manejador
/// falla varias veces seguidas, el mensaje va a la cola de mensajes muertos en vez de bloquear la cola.
/// </summary>
public class ConsumidorEventos(
    string cola,
    IServiceScopeFactory scopes,
    ConexionRabbitMq conexion,
    IOptions<RabbitMqOptions> opciones,
    ILogger<ConsumidorEventos> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var cn = await conexion.ObtenerAsync(ct);
                await using var canal = await cn.CreateChannelAsync(cancellationToken: ct);
                await canal.BasicQosAsync(0, opciones.Value.Prefetch, false, ct);

                var cerrado = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                canal.ChannelShutdownAsync += (_, e) =>
                {
                    cerrado.TrySetResult();
                    return Task.CompletedTask;
                };

                var consumidor = new AsyncEventingBasicConsumer(canal);
                consumidor.ReceivedAsync += (_, ea) => ProcesarAsync(canal, ea, ct);
                await canal.BasicConsumeAsync(cola, autoAck: false, consumer: consumidor, cancellationToken: ct);
                logger.LogInformation("Escuchando la cola {Cola}.", cola);

                await cerrado.Task.WaitAsync(ct); // hasta que se caiga el canal o se apague el servicio
                logger.LogWarning("Se cerró el canal de la cola {Cola}; reconectando.", cola);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning("RabbitMQ no disponible para consumir {Cola} ({Error}); reintento en 5 s.", cola, ex.Message);
            }

            try { await Task.Delay(TimeSpan.FromSeconds(5), ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ProcesarAsync(IChannel canal, BasicDeliverEventArgs ea, CancellationToken ct)
    {
        Sobre? sobre;
        try
        {
            sobre = Sobre.Leer(ea.Body.Span);
        }
        catch (JsonException)
        {
            sobre = null;
        }
        if (sobre is null)
        {
            logger.LogError("Mensaje ilegible en {Cola} ({Clave}); va a la cola de mensajes muertos.", cola, ea.RoutingKey);
            await canal.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
            return;
        }

        var intentos = Math.Max(1, opciones.Value.IntentosConsumo);
        for (var intento = 1; ; intento++)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var manejador = scope.ServiceProvider.GetServices<IManejadorEvento>().FirstOrDefault(m => m.Tipo == ea.RoutingKey);
                if (manejador is null)
                    logger.LogWarning("Evento {Tipo} sin manejador en {Cola}; se descarta.", ea.RoutingKey, cola);
                else
                {
                    await manejador.ManejarAsync(sobre, ct);
                    logger.LogInformation("Evento procesado: {Tipo} {IdEvento}{Reentrega}", sobre.Tipo, sobre.IdEvento,
                        ea.Redelivered ? " (reentregado)" : "");
                }
                await canal.BasicAckAsync(ea.DeliveryTag, multiple: false, CancellationToken.None);
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return; // sin ack: RabbitMQ lo reentrega al reconectar
            }
            catch (Exception ex) when (intento < intentos)
            {
                logger.LogWarning(ex, "Falló {Tipo} {IdEvento} (intento {Intento}/{Max}); reintentando.",
                    sobre.Tipo, sobre.IdEvento, intento, intentos);
                await Task.Delay(TimeSpan.FromSeconds(intento), ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Evento {Tipo} {IdEvento} enviado a {Dlq} tras {Max} intentos.",
                    sobre.Tipo, sobre.IdEvento, Colas.Muertos(cola), intentos);
                await canal.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: false, CancellationToken.None);
                return;
            }
        }
    }
}
