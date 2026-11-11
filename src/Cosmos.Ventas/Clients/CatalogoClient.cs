using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Cosmos.Ventas.Exceptions;

namespace Cosmos.Ventas.Clients;

public interface ICatalogoClient
{
    Task<HorarioCatalogo> ObtenerHorarioAsync(int idHorario, CancellationToken ct = default);
    Task<RutaCatalogo> ObtenerRutaAsync(int idRuta, CancellationToken ct = default);
    Task<BusCatalogo> ObtenerBusAsync(int idBus, CancellationToken ct = default);
    Task<PlanoCatalogo> ObtenerPlanoAsync(int idBus, CancellationToken ct = default);
    Task<TarifaCatalogo> ObtenerTarifaVigenteAsync(int idRuta, int idTipoServicio, DateOnly fecha, CancellationToken ct = default);
}

/// <summary>
/// Cliente tipado registrado con AddHttpClient (HttpClientFactory administra el
/// HttpClient y su handler; no se instancia a mano).
/// </summary>
public class CatalogoClient(HttpClient http) : ICatalogoClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public Task<HorarioCatalogo> ObtenerHorarioAsync(int idHorario, CancellationToken ct = default) =>
        Get<HorarioCatalogo>($"api/horarios/{idHorario}", ct);

    public Task<RutaCatalogo> ObtenerRutaAsync(int idRuta, CancellationToken ct = default) =>
        Get<RutaCatalogo>($"api/rutas/{idRuta}", ct);

    public Task<BusCatalogo> ObtenerBusAsync(int idBus, CancellationToken ct = default) =>
        Get<BusCatalogo>($"api/buses/{idBus}", ct);

    public Task<PlanoCatalogo> ObtenerPlanoAsync(int idBus, CancellationToken ct = default) =>
        Get<PlanoCatalogo>($"api/buses/{idBus}/plano", ct);

    public Task<TarifaCatalogo> ObtenerTarifaVigenteAsync(int idRuta, int idTipoServicio, DateOnly fecha, CancellationToken ct = default) =>
        Get<TarifaCatalogo>($"api/tarifas/vigente?idRuta={idRuta}&idTipoServicio={idTipoServicio}&fecha={fecha:yyyy-MM-dd}", ct);

    private async Task<T> Get<T>(string url, CancellationToken ct)
    {
        HttpResponseMessage resp;
        try
        {
            resp = await http.GetAsync(url, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new ServicioExternoException("Catálogo no está disponible en este momento.");
        }

        using (resp)
        {
            if (resp.IsSuccessStatusCode)
                return (await resp.Content.ReadFromJsonAsync<T>(Json, ct))!;

            var detalle = await LeerDetalle(resp, ct);
            throw resp.StatusCode switch
            {
                HttpStatusCode.NotFound => new NotFoundException(detalle ?? "Catálogo no encontró el recurso."),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    new ServicioExternoException("Catálogo rechazó la credencial del usuario."),
                _ => new ServicioExternoException($"Catálogo respondió {(int)resp.StatusCode}: {detalle}")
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

/// <summary>
/// Reenvía a Catálogo el JWT del usuario que hizo la petición a Ventas,
/// así Catálogo aplica sus propias reglas de autorización.
/// </summary>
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
