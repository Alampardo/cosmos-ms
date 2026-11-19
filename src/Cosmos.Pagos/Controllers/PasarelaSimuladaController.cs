using System.Globalization;
using System.Text.Encodings.Web;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Pasarelas;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Cosmos.Pagos.Controllers;

/// <summary>
/// Pantalla de la PASARELA SIMULADA (hace las veces del sitio externo de pago). Permite marcar el
/// cobro como pagado (opcionalmente por otro monto) o rechazado y, como Libélula, avisa al
/// callback_url con ?transaction_id=...&amp;identificador=.... Solo existe con Pasarela:Activa = Simulada.
/// </summary>
[ApiController]
[Route("pasarela-simulada")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class PasarelaSimuladaController(
    PasarelaSimulada pasarela,
    IOptions<PasarelaOptions> opciones,
    IHttpClientFactory http,
    ILogger<PasarelaSimuladaController> logger) : ControllerBase
{
    public const string ClienteAvisos = "avisos-pasarela";
    private static readonly HtmlEncoder Html = HtmlEncoder.Default;

    [HttpGet("{id}")]
    public async Task<IActionResult> Ver(string id)
    {
        if (!Activa) return NotFound();
        var t = await pasarela.ObtenerTransaccionAsync(id);
        return t is null ? NotFound() : Pagina(t, null);
    }

    [HttpPost("{id}/pagar")]
    public Task<IActionResult> Pagar(string id, [FromForm] string? monto) =>
        Resolver(id, pagada: true,
            decimal.TryParse(monto?.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var m) ? m : null);

    [HttpPost("{id}/rechazar")]
    public Task<IActionResult> Rechazar(string id) => Resolver(id, pagada: false, null);

    private async Task<IActionResult> Resolver(string id, bool pagada, decimal? monto)
    {
        if (!Activa) return NotFound();
        var t = await pasarela.ResolverAsync(id, pagada, monto);
        if (t is null) return NotFound();

        // Igual que Libélula: avisa al callback (pasa por el gateway, como lo haría un servidor externo).
        string aviso;
        try
        {
            var url = $"{t.CallbackUrl}?transaction_id={Uri.EscapeDataString(t.IdTransaccion)}&identificador={Uri.EscapeDataString(t.Identificador)}";
            using var r = await http.CreateClient(ClienteAvisos).GetAsync(url);
            aviso = $"Aviso enviado al comercio: HTTP {(int)r.StatusCode}.";
        }
        catch (Exception ex)
        {
            // El comercio igual se entera: su consulta periódica verifica el estado con la pasarela.
            logger.LogWarning("No se pudo avisar al callback {Url}: {Error}", t.CallbackUrl, ex.Message);
            aviso = "No se pudo avisar al comercio; lo verá en su próxima consulta.";
        }
        return Pagina(t, aviso);
    }

    private bool Activa => opciones.Value.Activa.Equals("Simulada", StringComparison.OrdinalIgnoreCase);

    private ContentResult Pagina(TransaccionSimulada t, string? aviso)
    {
        string E(string? s) => Html.Encode(s ?? "");
        var monto = t.Monto.ToString("0.00", CultureInfo.InvariantCulture);
        var qr = PasarelaSimulada.GenerarQr($"{opciones.Value.UrlPublicaSimulada.TrimEnd('/')}/pasarela-simulada/{t.IdTransaccion}",
                                            t.Identificador, t.Monto, t.Moneda);
        var (color, texto) = t.Estado switch
        {
            EstadoSimulada.Pagada => ("#1a7f37", $"PAGADA: Bs {t.MontoPagado?.ToString("0.00", CultureInfo.InvariantCulture)}"),
            EstadoSimulada.Rechazada => ("#cf222e", "RECHAZADA"),
            _ => ("#9a6700", "PENDIENTE")
        };
        var acciones = t.Estado == EstadoSimulada.Pendiente
            ? $"""
               <form method="post" action="{E(t.IdTransaccion)}/pagar">
                 <label>Monto que paga el cliente (Bs)
                   <input name="monto" value="{monto}" inputmode="decimal"></label>
                 <small>Cámbielo para simular un pago por un importe distinto.</small>
                 <button class="ok">Marcar como pagado</button>
               </form>
               <form method="post" action="{E(t.IdTransaccion)}/rechazar">
                 <button class="no">Rechazar pago</button>
               </form>
               """
            : "";
        var volver = t.Estado != EstadoSimulada.Pendiente && !string.IsNullOrEmpty(t.UrlRetorno)
            ? $"<p><a href=\"{E(t.UrlRetorno)}\">Volver al comercio</a></p>" : "";

        var avisoHtml = aviso is null ? "" : $"<p class=\"aviso\">{E(aviso)}</p>";
        var html = $$"""
            <!doctype html>
            <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <base href="/pasarela-simulada/">
            <title>Pasarela simulada</title>
            <style>
              body { font-family: system-ui, sans-serif; background:#f6f8fa; color:#1f2328; margin:0; padding:16px; }
              main { max-width:420px; margin:24px auto; background:#fff; border:1px solid #d0d7de; border-radius:12px; padding:24px; }
              h1 { font-size:1.1rem; margin:0 0 4px; } .aviso { background:#fff8c5; padding:8px; border-radius:6px; font-size:.9rem; }
              .monto { font-size:2rem; font-weight:700; margin:12px 0; } .estado { color:{{color}}; font-weight:700; }
              img { display:block; width:220px; height:220px; margin:12px auto; image-rendering:pixelated; }
              dl { display:grid; grid-template-columns:auto 1fr; gap:4px 12px; font-size:.85rem; word-break:break-all; } dt { color:#59636e; }
              form { display:grid; gap:6px; margin-top:12px; } input { padding:8px; font-size:1rem; } small { color:#59636e; }
              button { padding:10px; font-size:1rem; border:0; border-radius:8px; color:#fff; cursor:pointer; }
              .ok { background:#1a7f37; } .no { background:#cf222e; }
            </style></head>
            <body><main>
              <p class="aviso">Pasarela SIMULADA para demostración. No mueve dinero real.</p>
              <h1>{{E(t.Descripcion)}}</h1>
              <div class="monto">Bs {{monto}}</div>
              <img alt="QR de pago" src="{{qr}}">
              <dl>
                <dt>Referencia</dt><dd>{{E(t.Identificador)}}</dd>
                <dt>Transacción</dt><dd>{{E(t.IdTransaccion)}}</dd>
                <dt>Estado</dt><dd class="estado">{{texto}}</dd>
              </dl>
              {{avisoHtml}}
              {{acciones}}
              {{volver}}
            </main></body></html>
            """;
        return Content(html, "text/html; charset=utf-8");
    }
}
