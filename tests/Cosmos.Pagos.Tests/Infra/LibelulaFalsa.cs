using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cosmos.Pagos.Pasarelas;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Cosmos.Pagos.Tests.Infra;

/// <summary>
/// La API de Libélula en memoria, con el contrato de su guía de integración: REGISTRAR DEUDA y
/// CONSULTAR PAGOS. Ninguna prueba sale a la red: cualquier otra ruta o host falla.
/// </summary>
public class LibelulaFalsa : HttpMessageHandler
{
    public const string AppKey = "appkey-de-prueba";
    public const string Host = "www.todotix.com:10888";

    public record Deuda(string Identificador, string IdTransaccion, decimal Monto, string CallbackUrl, JsonObject Cuerpo);
    public record PagoRecibido(string Identificador, string IdTransaccion, decimal Monto, DateTime Fecha);

    public ConcurrentDictionary<string, Deuda> Deudas { get; } = new();
    public ConcurrentDictionary<string, PagoRecibido> Pagos { get; } = new();
    private int _consultas;
    public int Consultas => _consultas;

    /// <summary>El cliente paga en Libélula (opcionalmente otro monto).</summary>
    public Deuda Pagar(string identificador, decimal? monto = null)
    {
        var d = Deudas[identificador];
        Pagos[identificador] = new PagoRecibido(identificador, d.IdTransaccion, monto ?? d.Monto, DateTime.Now);
        return d;
    }

    /// <summary>
    /// Lo que hace Libélula tras el pago: GET al callback_url registrado agregando transaction_id. En
    /// producción (verificado el 2026-11-25) transaction_id trae el IDENTIFICADOR de la deuda, no su id_transaccion.
    /// Devuelve la ruta relativa para llamarla en el servidor de pruebas.
    /// </summary>
    public string UrlAviso(string identificador, string? transactionId = null)
    {
        var d = Deudas[identificador];
        var url = PasarelaLibelula.ConParametro(d.CallbackUrl, "transaction_id", transactionId ?? identificador);
        return new Uri(url).PathAndQuery;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var uri = request.RequestUri!;
        if (uri.Authority != Host) throw new InvalidOperationException($"La prueba intentó salir a {uri}.");
        var cuerpo = JsonNode.Parse(await request.Content!.ReadAsStringAsync(ct))!.AsObject();
        if ((string?)cuerpo["appkey"] != AppKey) return Responder(new { error = 1, mensaje = "appkey inválida" });

        switch (uri.AbsolutePath)
        {
            case "/rest/deuda/registrar":
            {
                var identificador = (string)cuerpo["identificador"]!;
                var monto = cuerpo["lineas_detalle_deuda"]!.AsArray()
                    .Sum(l => (decimal)l!["cantidad"]! * ((decimal)l["costo_unitario"]! - ((decimal?)l["descuento_unitario"] ?? 0m)));
                var tx = Guid.NewGuid().ToString();
                Deudas[identificador] = new Deuda(identificador, tx, monto, (string)cuerpo["callback_url"]!, cuerpo);
                return Responder(new
                {
                    error = 0, mensaje = "Deuda registrada", id_transaccion = tx,
                    url_pasarela_pagos = $"https://pagos.libelula.bo/pagar/{tx}",
                    qr_simple_url = $"https://libelula.bo/qr/{tx}.png",
                    codigo_recaudacion = "7779" + Math.Abs(tx.GetHashCode()).ToString()[..6]
                });
            }
            case "/rest/deuda/consultar_pagos":
            {
                Interlocked.Increment(ref _consultas);
                var desde = DateTime.Parse((string)cuerpo["fecha_inicial"]!);
                var hasta = DateTime.Parse((string)cuerpo["fecha_final"]!);
                var datos = Pagos.Values.Where(p => p.Fecha >= desde && p.Fecha <= hasta).Select(p => new
                {
                    descripcion = "Pago", id_transaccion = p.IdTransaccion, identificador = p.Identificador,
                    fecha_pago = p.Fecha.ToString("yyyy-MM-dd HH:mm:ss"), monto_pagado = p.Monto, forma_pago = "QR SIMPLE", facturas = Array.Empty<object>()
                }).ToList();
                return Responder(new { error = 0, mensaje = $"{datos.Count} pagos encontrados.", id_transaccion = (string?)null, datos });
            }
            default:
                return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static HttpResponseMessage Responder(object o) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(o), Encoding.UTF8, "application/json") };
}

/// <summary>Cosmos.Pagos con Pasarela:Proveedor = Libelula contra <see cref="LibelulaFalsa"/>, en su propia base.</summary>
public class LibelulaFactory : PagosFactory
{
    public LibelulaFalsa Libelula { get; } = new();
    protected override string NombreBase => "db_cosmos_pagos_test_libelula";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Pasarela:Proveedor", "Libelula");
        // En producción viene de la variable de entorno; aquí, de la configuración en memoria (nunca de un archivo).
        builder.UseSetting("LIBELULA_APPKEY", LibelulaFalsa.AppKey);
        builder.ConfigureServices(s =>
            s.AddHttpClient<PasarelaLibelula>().ConfigurePrimaryHttpMessageHandler(() => Libelula));
    }
}
