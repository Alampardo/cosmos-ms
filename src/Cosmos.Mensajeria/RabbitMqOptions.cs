namespace Cosmos.Mensajeria;

public class RabbitMqOptions
{
    public const string Seccion = "RabbitMq";

    /// <summary>false = no se conecta al broker (pruebas): los eventos quedan en la tabla mensaje_saliente.</summary>
    public bool Habilitado { get; set; } = true;
    public string Uri { get; set; } = "amqp://guest:guest@localhost:5672/";
    /// <summary>Nombre del servicio; se guarda como Origen del evento y AppId del mensaje.</summary>
    public string Servicio { get; set; } = "cosmos";
    /// <summary>Cada cuánto revisa el publicador la tabla mensaje_saliente si nadie lo despierta antes.</summary>
    public int IntervaloOutboxMs { get; set; } = 1000;
    /// <summary>Intentos de procesar un mensaje antes de enviarlo a la cola de mensajes muertos (.dlq).</summary>
    public int IntentosConsumo { get; set; } = 3;
    public ushort Prefetch { get; set; } = 10;
}
