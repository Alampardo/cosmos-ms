using System.Text.Json;

namespace Cosmos.Mensajeria;

/// <summary>
/// Envoltura común de todos los mensajes. <see cref="IdEvento"/> viaja también como MessageId de
/// AMQP. La entrega es "al menos una vez": un consumidor puede recibir el mismo evento dos veces y
/// debe ser idempotente.
/// </summary>
public record Sobre(string IdEvento, string Tipo, DateTime Fecha, string Origen, JsonElement Datos)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public T DatosComo<T>() =>
        Datos.Deserialize<T>(Json) ?? throw new JsonException($"El evento {Tipo} no trae datos.");

    public static Sobre Crear<T>(string tipo, string origen, T datos) =>
        new(Guid.NewGuid().ToString(), tipo, DateTime.Now, origen, JsonSerializer.SerializeToElement(datos, Json));

    public string Serializar() => JsonSerializer.Serialize(this, Json);

    public static Sobre? Leer(ReadOnlySpan<byte> utf8) => JsonSerializer.Deserialize<Sobre>(utf8, Json);
}
