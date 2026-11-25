using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cosmos.Mensajeria;
using Cosmos.Pagos.Tests.Infra;
using MySqlConnector;

namespace Cosmos.Pagos.Tests;

/// <summary>
/// Flujo completo con Pasarela:Proveedor = Libelula: registro de la deuda y callback, contra la API de
/// Libélula simulada en memoria (<see cref="LibelulaFalsa"/>). Sin red real. Base propia en MySQL.
/// </summary>
public class LibelulaCallbackTests(LibelulaFactory app) : IClassFixture<LibelulaFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static int _usuario = 5000;

    [Fact]
    public async Task Registro_exitoso_envia_la_deuda_y_guarda_lo_que_devuelve_Libelula()
    {
        var (pago, _) = await NuevoPago(120m, asientos: 2);
        var identificador = pago.GetProperty("identificador").GetString()!;
        var deuda = app.Libelula.Deudas[identificador];

        // Lo enviado: la referencia CSM-PAG-..., BOB, el callback con el identificador y un renglón por asiento.
        Assert.StartsWith("CSM-PAG-", identificador);
        Assert.Equal(LibelulaFalsa.AppKey, (string?)deuda.Cuerpo["appkey"]);
        Assert.Equal("BOB", (string?)deuda.Cuerpo["moneda"]);
        Assert.Equal($"http://localhost/api/pasarela/callback?identificador={identificador}", deuda.CallbackUrl);
        Assert.StartsWith("http", (string?)deuda.Cuerpo["url_retorno"]);
        var lineas = deuda.Cuerpo["lineas_detalle_deuda"]!.AsArray();
        Assert.Equal(2, lineas.Count);
        Assert.All(lineas, l => Assert.Equal(120m, (decimal)l!["costo_unitario"]!));
        Assert.Equal(240m, deuda.Monto);

        // Lo guardado y mostrado: el QR de Libélula (no uno local), su pasarela, transacción y código de recaudación.
        Assert.Equal("LIBELULA", pago.GetProperty("pasarela").GetString());
        Assert.Equal(deuda.IdTransaccion, pago.GetProperty("idTransaccion").GetString());
        Assert.Equal($"https://libelula.bo/qr/{deuda.IdTransaccion}.png", pago.GetProperty("qr").GetString());
        Assert.Equal($"https://pagos.libelula.bo/pagar/{deuda.IdTransaccion}", pago.GetProperty("urlPasarela").GetString());
        Assert.StartsWith("7779", pago.GetProperty("codigoRecaudacion").GetString());
        Assert.Equal("PENDIENTE", await EstadoPago(pago));
        // Con Libélula activa, la pasarela simulada no existe.
        Assert.Equal(HttpStatusCode.NotFound, (await app.Anonimo().GetAsync($"/pasarela-simulada/{deuda.IdTransaccion}")).StatusCode);
    }

    [Fact]
    public async Task Callback_valido_verifica_con_Libelula_y_acredita()
    {
        var (pago, _) = await NuevoPago(80m);
        var identificador = pago.GetProperty("identificador").GetString()!;

        // Antes de pagar, un aviso (falso) con los datos correctos no acredita: Libélula no informa el pago.
        Assert.Equal("PENDIENTE", await Avisar(app.Libelula.UrlAviso(identificador)));
        Assert.Equal(0, await Eventos(pago, Mensajeria.Eventos.PagoConfirmado));

        app.Libelula.Pagar(identificador);
        var consultas = app.Libelula.Consultas;
        Assert.Equal("CONFIRMADO", await Avisar(app.Libelula.UrlAviso(identificador)));
        Assert.True(app.Libelula.Consultas > consultas, "El callback debe consultar CONSULTAR PAGOS antes de acreditar.");

        Assert.Equal("CONFIRMADO", await EstadoPago(pago));
        var eventos = await LeerEventos(pago);
        var confirmado = Assert.Single(eventos, e => e.Tipo == Mensajeria.Eventos.PagoConfirmado);
        var datos = confirmado.Datos.Deserialize<PagoConfirmadoEvento>(Json)!;
        Assert.Equal((80m, "LIBELULA", pago.GetProperty("idTransaccion").GetString()), (datos.Monto, datos.Pasarela, datos.IdTransaccion));
    }

    [Fact]
    public async Task Callback_acepta_como_transaction_id_el_identificador_o_el_id_de_Libelula()
    {
        // Como lo manda Libélula en producción, pero sin el identificador en la URL: transaction_id=CSM-PAG-…
        var (p1, _) = await NuevoPago(30m);
        var id1 = p1.GetProperty("identificador").GetString()!;
        app.Libelula.Pagar(id1);
        Assert.Equal("CONFIRMADO", await Avisar($"/api/pasarela/callback?transaction_id={id1}"));

        // Con el id_transaccion que devolvió REGISTRAR DEUDA (lo que describe la guía v2.7).
        var (p2, _) = await NuevoPago(30m);
        var id2 = p2.GetProperty("identificador").GetString()!;
        var deuda = app.Libelula.Pagar(id2);
        Assert.Equal("CONFIRMADO", await Avisar(app.Libelula.UrlAviso(id2, transactionId: deuda.IdTransaccion)));

        // El identificador de OTRO cobro como transaction_id no vale.
        var (p3, _) = await NuevoPago(30m);
        var id3 = p3.GetProperty("identificador").GetString()!;
        app.Libelula.Pagar(id3);
        Assert.Equal("DESCARTADO", await Avisar(app.Libelula.UrlAviso(id3, transactionId: id1)));
        Assert.Equal("PENDIENTE", await EstadoPago(p3));
    }

    [Fact]
    public async Task Callback_con_identificador_inexistente_se_descarta_sin_consultar_ni_acreditar()
    {
        var (pago, _) = await NuevoPago(50m);
        var identificador = pago.GetProperty("identificador").GetString()!;
        var deuda = app.Libelula.Pagar(identificador); // pagado de verdad en Libélula
        var consultas = app.Libelula.Consultas;

        Assert.Equal("DESCARTADO", await Avisar($"/api/pasarela/callback?identificador=CSM-PAG-NOEXISTE&transaction_id={deuda.IdTransaccion}"));
        Assert.Equal("DESCARTADO", await Avisar("/api/pasarela/callback?transaction_id=tx-inventada"));
        Assert.Equal("DESCARTADO", await Avisar("/api/pasarela/callback"));
        // Identificador real con una transacción que no es la suya: también se descarta.
        Assert.Equal("DESCARTADO", await Avisar(app.Libelula.UrlAviso(identificador, transactionId: Guid.NewGuid().ToString())));

        Assert.Equal(consultas, app.Libelula.Consultas); // ni siquiera se preguntó a Libélula
        Assert.Equal("PENDIENTE", await EstadoPago(pago));
        Assert.Equal(0, await Eventos(pago));
    }

    [Fact]
    public async Task Callback_con_monto_distinto_no_acredita_y_registra_la_devolucion()
    {
        var (pago, _) = await NuevoPago(100m);
        var identificador = pago.GetProperty("identificador").GetString()!;
        app.Libelula.Pagar(identificador, monto: 60m);

        Assert.Equal("RECHAZADO", await Avisar(app.Libelula.UrlAviso(identificador)));

        Assert.Equal("RECHAZADO", await EstadoPago(pago));
        Assert.Equal(0, await Eventos(pago, Mensajeria.Eventos.PagoConfirmado)); // Ventas no emite boletos
        Assert.Equal(1, await Eventos(pago, Mensajeria.Eventos.PagoRechazado));  // libera los asientos
        Assert.Equal("MONTO_INCORRECTO|60.00", await Escalar(
            $"SELECT CAST(CONCAT(motivo, '|', monto) AS CHAR) FROM devolucion WHERE id_pago = {pago.GetProperty("idPago").GetInt32()}"));
    }

    [Fact]
    public async Task Callback_repetido_acredita_una_sola_vez()
    {
        var (pago, _) = await NuevoPago(70m);
        var identificador = pago.GetProperty("identificador").GetString()!;
        app.Libelula.Pagar(identificador);
        var url = app.Libelula.UrlAviso(identificador);

        // Libélula reintenta y además llegan juntos: 10 avisos simultáneos y uno más después.
        var estados = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Avisar(url)));
        Assert.All(estados, e => Assert.Equal("CONFIRMADO", e));
        Assert.Equal("CONFIRMADO", await Avisar(url));

        Assert.Equal(1, await Eventos(pago, Mensajeria.Eventos.PagoConfirmado));
        Assert.Equal("70.00", (await Escalar($"SELECT CAST(monto_acreditado AS CHAR) FROM pago WHERE id_pago = {pago.GetProperty("idPago").GetInt32()}"))?.ToString());
    }

    // =====================================================================
    //  Ayudas
    // =====================================================================

    private async Task<(JsonElement Pago, int Usuario)> NuevoPago(decimal precio, int asientos = 1)
    {
        var u = Interlocked.Increment(ref _usuario);
        var idReserva = app.Ventas.Nueva(u, precio, asientos);
        var r = await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>(Json), u);
    }

    /// <summary>Llama al callback público (sin token) y devuelve el estado que responde. Siempre HTTP 200.</summary>
    private async Task<string?> Avisar(string rutaRelativa)
    {
        var r = await app.Anonimo().GetAsync(rutaRelativa);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("estado").GetString();
    }

    private async Task<string?> EstadoPago(JsonElement pago) =>
        (string?)await Escalar($"SELECT estado FROM pago WHERE id_pago = {pago.GetProperty("idPago").GetInt32()}");

    private async Task<int> Eventos(JsonElement pago, string? tipo = null) =>
        (await LeerEventos(pago)).Count(e => tipo is null || e.Tipo == tipo);

    private async Task<List<Sobre>> LeerEventos(JsonElement pago)
    {
        await using var cn = new MySqlConnection(app.ConexionPropia);
        await cn.OpenAsync();
        var cmd = new MySqlCommand($"SELECT contenido FROM mensaje_saliente WHERE contenido LIKE '%\"idPago\":{pago.GetProperty("idPago").GetInt32()},%' ORDER BY id_mensaje", cn);
        var lista = new List<Sobre>();
        await using var dr = await cmd.ExecuteReaderAsync();
        while (await dr.ReadAsync()) lista.Add(Sobre.Leer(System.Text.Encoding.UTF8.GetBytes(dr.GetString(0)))!);
        return lista;
    }

    private async Task<object?> Escalar(string sql)
    {
        await using var cn = new MySqlConnection(app.ConexionPropia);
        await cn.OpenAsync();
        return await new MySqlCommand(sql, cn).ExecuteScalarAsync();
    }
}
