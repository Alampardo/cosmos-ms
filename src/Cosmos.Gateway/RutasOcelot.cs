using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cosmos.Gateway;

/// <summary>
/// Carga ocelot.json reemplazando el nombre lógico de cada destino ("Host": "ventas", "Port": 0) por
/// la dirección real de la sección Servicios de la configuración ("localhost:5003" en desarrollo,
/// "ventas:8080" en Docker, por variable de entorno Servicios__ventas). Así ninguna dirección queda
/// escrita en el archivo de rutas.
/// </summary>
public static class RutasOcelot
{
    public static IConfigurationBuilder AgregarRutasOcelot(this IConfigurationBuilder config, IConfiguration actual, string archivo)
    {
        var raiz = JsonNode.Parse(File.ReadAllText(archivo), documentOptions: new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        }) ?? throw new InvalidOperationException($"{archivo} está vacío.");

        var servicios = actual.GetSection("Servicios");
        foreach (var ruta in raiz["Routes"]?.AsArray() ?? [])
            foreach (var destino in ruta?["DownstreamHostAndPorts"]?.AsArray() ?? [])
            {
                var nombre = destino!["Host"]!.GetValue<string>();
                var direccion = servicios[nombre]
                    ?? throw new InvalidOperationException(
                        $"Falta la dirección del servicio '{nombre}' (configure Servicios:{nombre}, p. ej. Servicios__{nombre}=host:puerto).");
                var (host, puerto) = Separar(nombre, direccion);
                destino["Host"] = host;
                destino["Port"] = puerto;
            }

        // BaseUrl: la dirección pública del gateway (la que ve el navegador).
        if (actual["Gateway:UrlPublica"] is { Length: > 0 } publica && raiz["GlobalConfiguration"] is JsonObject global)
            global["BaseUrl"] = publica;

        return config.AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(raiz.ToJsonString())));
    }

    private static (string Host, int Puerto) Separar(string nombre, string direccion)
    {
        var limpia = direccion.Replace("http://", "").TrimEnd('/');
        var i = limpia.LastIndexOf(':');
        if (i <= 0 || !int.TryParse(limpia[(i + 1)..], out var puerto))
            throw new InvalidOperationException($"Servicios:{nombre} debe tener la forma host:puerto (se recibió '{direccion}').");
        return (limpia[..i], puerto);
    }
}
