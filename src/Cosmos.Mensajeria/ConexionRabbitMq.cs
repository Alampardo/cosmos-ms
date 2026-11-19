using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Cosmos.Mensajeria;

/// <summary>
/// Conexión única por proceso (las conexiones AMQP son caras; los canales, baratos). Si el broker
/// no está, lanza y quien llama reintenta más tarde: el servicio arranca y atiende HTTP igual.
/// Al conectar declara la topología completa (idempotente).
/// </summary>
public sealed class ConexionRabbitMq(IOptions<RabbitMqOptions> opciones, ILogger<ConexionRabbitMq> logger) : IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IConnection? _conexion;

    public async Task<IConnection> ObtenerAsync(CancellationToken ct)
    {
        if (_conexion is { IsOpen: true }) return _conexion;
        await _lock.WaitAsync(ct);
        try
        {
            if (_conexion is { IsOpen: true }) return _conexion;
            if (_conexion is not null)
            {
                try { await _conexion.DisposeAsync(); } catch { /* conexión ya muerta */ }
                _conexion = null;
            }

            var factory = new ConnectionFactory
            {
                Uri = new Uri(opciones.Value.Uri),
                ClientProvidedName = opciones.Value.Servicio,
                // La reconexión la hacen el publicador y el consumidor (bucles con reintento), no la librería.
                AutomaticRecoveryEnabled = false
            };
            var cn = await factory.CreateConnectionAsync(ct);
            await DeclararTopologiaAsync(cn, ct);
            _conexion = cn;
            logger.LogInformation("Conectado a RabbitMQ ({Uri}) como {Servicio}.", factory.Endpoint, opciones.Value.Servicio);
            return cn;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// cosmos.eventos (topic, durable) -> una cola durable por servicio, enlazada a sus eventos.
    /// Cada cola tiene su cola de mensajes muertos (&lt;cola&gt;.dlq) vía cosmos.eventos.dlx (direct).
    /// </summary>
    public static async Task DeclararTopologiaAsync(IConnection cn, CancellationToken ct)
    {
        await using var ch = await cn.CreateChannelAsync(cancellationToken: ct);
        await ch.ExchangeDeclareAsync(Eventos.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: ct);
        await ch.ExchangeDeclareAsync(Eventos.ExchangeMuertos, ExchangeType.Direct, durable: true, autoDelete: false, cancellationToken: ct);

        foreach (var (cola, claves) in Colas.Enlaces)
        {
            var argumentos = new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = Eventos.ExchangeMuertos,
                ["x-dead-letter-routing-key"] = cola
            };
            await ch.QueueDeclareAsync(cola, durable: true, exclusive: false, autoDelete: false, arguments: argumentos, cancellationToken: ct);
            foreach (var clave in claves)
                await ch.QueueBindAsync(cola, Eventos.Exchange, clave, cancellationToken: ct);

            await ch.QueueDeclareAsync(Colas.Muertos(cola), durable: true, exclusive: false, autoDelete: false, cancellationToken: ct);
            await ch.QueueBindAsync(Colas.Muertos(cola), Eventos.ExchangeMuertos, cola, cancellationToken: ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_conexion is not null)
            try { await _conexion.CloseAsync(); await _conexion.DisposeAsync(); } catch { /* apagando */ }
    }
}
