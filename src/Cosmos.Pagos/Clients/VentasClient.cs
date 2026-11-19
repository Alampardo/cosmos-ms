using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Pagos.Exceptions;

namespace Cosmos.Pagos.Clients;

/// <summary>Lo que Pagos necesita de una reserva de Ventas. El monto a cobrar es <see cref="Total"/>.</summary>
public record ReservaVentas(
    int IdReserva,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    ClienteVentas Cliente,
    string Estado,
    DateTime ExpiraEn,
    decimal Total,
    int? IdVenta,
    IReadOnlyList<AsientoVentas> Asientos);

public record ClienteVentas(string Documento, string Nombres, string Apellidos, string? Email, string? Telefono);
public record PersonaVentas(string Documento, string Nombres, string Apellidos);
public record AsientoVentas(short NumeroAsiento, PersonaVentas Pasajero, decimal Precio);

public interface IVentasClient
{
    /// <summary>GET /api/reservas/{id} de Ventas, con el JWT del usuario (Ventas aplica sus reglas: dueño o VENTAS_VER).</summary>
    Task<ReservaVentas> ObtenerReservaAsync(int idReserva, CancellationToken ct = default);
}

/// <summary>Cliente tipado (HttpClientFactory).</summary>
public class VentasClient(HttpClient http) : IVentasClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task<ReservaVentas> ObtenerReservaAsync(int idReserva, CancellationToken ct = default)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await http.GetAsync($"api/reservas/{idReserva}", ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new ServicioExternoException("Ventas no está disponible en este momento.");
        }

        using (resp)
        {
            if (resp.IsSuccessStatusCode)
                return (await resp.Content.ReadFromJsonAsync<ReservaVentas>(Json, ct))!;

            var detalle = await LeerDetalle(resp, ct);
            throw resp.StatusCode switch
            {
                HttpStatusCode.NotFound => new NotFoundException(detalle ?? $"No existe la reserva {idReserva}."),
                HttpStatusCode.Forbidden => new ForbiddenException(detalle ?? "No puede pagar reservas de otros usuarios."),
                HttpStatusCode.Unauthorized => new ServicioExternoException("Ventas rechazó la credencial del usuario."),
                _ => new ServicioExternoException($"Ventas respondió {(int)resp.StatusCode}: {detalle}")
            };
        }
    }

    private static async Task<string?> LeerDetalle(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return doc.RootElement.TryGetProperty("detail", out var d) ? d.GetString() : null;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>Reenvía a Ventas el JWT del usuario que pidió el cobro.</summary>
public class ReenviarTokenHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var auth = accessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrEmpty(auth) && AuthenticationHeaderValue.TryParse(auth, out var valor))
            request.Headers.Authorization = valor;
        return base.SendAsync(request, ct);
    }
}
