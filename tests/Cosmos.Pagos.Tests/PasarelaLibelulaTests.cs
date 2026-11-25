using System.Net;
using System.Text;
using System.Text.Json;
using Cosmos.Pagos.Exceptions;
using Cosmos.Pagos.Pasarelas;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Cosmos.Pagos.Tests;

/// <summary>Pruebas unitarias de PasarelaLibelula con un HTTP falso (sin red, sin credenciales reales).</summary>
public class PasarelaLibelulaTests
{
    [Fact]
    public async Task Registrar_deuda_envia_el_contrato_de_Libelula_y_lee_su_respuesta()
    {
        var http = new HttpFalso("""
            { "error": 0, "mensaje": "ok", "url_pasarela_pagos": "https://pagos.libelula.bo/abc",
              "id_transaccion": "TX-77", "codigo_recaudacion": "REC-9", "qr_simple_url": "https://libelula.bo/qr/abc.png" }
            """);
        var pasarela = Crear(http, appKey: "clave-prueba");

        var cobro = await pasarela.GenerarCobroAsync(new SolicitudCobro(
            "CSM-PAG-1", "Reserva 5", 240m, "BOB", new ClienteCobro("1234567", "Ana", "Rojas", "ana@correo.bo"),
            [new LineaCobro("Pasaje SCZ-CBBA asiento 1", 1, 120m, 0m), new LineaCobro("Pasaje SCZ-CBBA asiento 2", 1, 120m, 0m)],
            "https://cosmos.bo/api/pasarela/callback", "https://cosmos.bo/retorno"));

        Assert.Equal(HttpMethod.Post, http.Metodo);
        Assert.Equal("http://www.todotix.com:10888/rest/deuda/registrar", http.Url); // ambiente de testing por defecto
        var j = JsonDocument.Parse(http.Cuerpo!).RootElement;
        Assert.Equal("clave-prueba", j.GetProperty("appkey").GetString());
        Assert.Equal("CSM-PAG-1", j.GetProperty("identificador").GetString());
        // Libélula solo agrega transaction_id al avisar: el identificador viaja en el propio callback_url.
        Assert.Equal("https://cosmos.bo/api/pasarela/callback?identificador=CSM-PAG-1", j.GetProperty("callback_url").GetString());
        Assert.Equal("https://cosmos.bo/retorno", j.GetProperty("url_retorno").GetString());
        Assert.Equal("BOB", j.GetProperty("moneda").GetString());
        Assert.Equal("ana@correo.bo", j.GetProperty("email_cliente").GetString());
        var lineas = j.GetProperty("lineas_detalle_deuda");
        Assert.Equal(2, lineas.GetArrayLength());
        Assert.Equal("Pasaje SCZ-CBBA asiento 1", lineas[0].GetProperty("concepto").GetString());
        Assert.Equal(1, lineas[0].GetProperty("cantidad").GetInt32());
        Assert.Equal(120m, lineas[0].GetProperty("costo_unitario").GetDecimal());
        Assert.Equal(0m, lineas[0].GetProperty("descuento_unitario").GetDecimal());

        Assert.Equal(new CobroGenerado("TX-77", "https://pagos.libelula.bo/abc", "https://libelula.bo/qr/abc.png", "REC-9"), cobro);
    }

    [Fact]
    public async Task Un_error_de_Libelula_o_la_falta_de_credenciales_se_informan_como_servicio_externo()
    {
        var conError = Crear(new HttpFalso("""{ "error": 1, "mensaje": "appkey inválida" }"""), "x");
        var ex = await Assert.ThrowsAsync<ServicioExternoException>(() => conError.GenerarCobroAsync(Solicitud()));
        Assert.Contains("appkey inválida", ex.Message);

        var http = new HttpFalso("{}");
        await Assert.ThrowsAsync<ServicioExternoException>(() => Crear(http, appKey: "").GenerarCobroAsync(Solicitud()));
        Assert.Null(http.Url); // sin credenciales ni siquiera se llama
    }

    [Theory]
    // Respuesta de CONSULTAR PAGOS (guía v2.7): solo lista pagos efectivos, con identificador y transacción.
    [InlineData("""{ "error": 0, "mensaje": "1 pagos encontrados.", "datos": [ { "identificador": "CSM-PAG-1", "id_transaccion": "TX-77", "fecha_pago": "2026-11-25 10:15:30", "monto_pagado": 240, "forma_pago": "QR SIMPLE" } ] }""",
        EstadoTransaccion.Pagada, 240.0)]
    [InlineData("""{ "error": 0, "mensaje": "0 pagos encontrados.", "datos": [] }""", EstadoTransaccion.Pendiente, null)]
    // Otro cobro pagado, o el mismo identificador con OTRA transacción: no cuenta.
    [InlineData("""{ "error": 0, "datos": [ { "identificador": "CSM-PAG-9", "id_transaccion": "TX-77", "monto_pagado": "240.00" }, { "identificador": "CSM-PAG-1", "id_transaccion": "TX-OTRA", "monto_pagado": "240.00" } ] }""",
        EstadoTransaccion.Pendiente, null)]
    public async Task Verificar_busca_el_pago_en_consultar_pagos(string respuesta, EstadoTransaccion esperado, double? monto)
    {
        var http = new HttpFalso(respuesta);
        var registrado = new DateTime(2026, 11, 25, 10, 0, 0);
        var estado = await Crear(http, "x").VerificarAsync("CSM-PAG-1", "TX-77", registrado);
        Assert.Equal(esperado, estado.Estado);
        Assert.Equal(monto is null ? null : (decimal)monto, estado.MontoPagado);
        if (esperado == EstadoTransaccion.Pagada) Assert.Equal(new DateTime(2026, 11, 25, 10, 15, 30), estado.FechaPago);

        Assert.Equal("http://www.todotix.com:10888/rest/deuda/consultar_pagos", http.Url);
        var j = JsonDocument.Parse(http.Cuerpo!).RootElement;
        Assert.Equal("x", j.GetProperty("appkey").GetString());
        Assert.Equal("2026-11-24 10:00:00", j.GetProperty("fecha_inicial").GetString()); // un día antes del registro
    }

    [Fact]
    public async Task Verificar_con_error_de_Libelula_no_acredita_sino_que_falla()
    {
        var http = new HttpFalso("""{ "error": 1, "mensaje": "appkey inválida" }""");
        await Assert.ThrowsAsync<ServicioExternoException>(() => Crear(http, "x").VerificarAsync("CSM-PAG-1", "TX-77", DateTime.Now));
    }

    private static SolicitudCobro Solicitud() => new("CSM-PAG-2", "x", 10m, "BOB", new ClienteCobro("1", "A", "B", null),
        [new LineaCobro("x", 1, 10m, 0m)], "https://c/cb", "https://c/r");

    private static PasarelaLibelula Crear(HttpFalso http, string appKey) =>
        new(new HttpClient(http) { BaseAddress = new Uri(new LibelulaOptions().BaseUrl) },
            Options.Create(new LibelulaOptions { AppKey = appKey }), NullLogger<PasarelaLibelula>.Instance);

    private sealed class HttpFalso(string respuesta) : HttpMessageHandler
    {
        public HttpMethod? Metodo { get; private set; }
        public string? Url { get; private set; }
        public string? Cuerpo { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Metodo = request.Method;
            Url = request.RequestUri!.ToString();
            Cuerpo = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(respuesta, Encoding.UTF8, "application/json") };
        }
    }
}
