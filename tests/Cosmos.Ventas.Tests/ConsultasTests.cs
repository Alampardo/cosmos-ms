using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Ventas.Tests.Infra;

namespace Cosmos.Ventas.Tests;

/// <summary>Búsqueda y consultas paginadas en la base, anulación con motivo y datos para el frontend.</summary>
[Collection(VentasCollection.Nombre)]
public class ConsultasTests(VentasFactory app)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int _bus = 2000;

    [Fact]
    public async Task La_busqueda_de_viajes_pagina_en_el_backend_e_incluye_la_tarifa()
    {
        var fechas = new List<string>();
        for (var i = 0; i < 3; i++) fechas.Add((await Programar()).GetProperty("fechaSalida").GetString()!);

        // Filtra por una fecha concreta: exactamente un viaje, con el precio vigente de Catálogo.
        var una = await Get($"/api/viajes?idOrigen=1&idDestino=2&fecha={fechas[1]}");
        Assert.Equal(1, una.GetProperty("total").GetInt32());
        Assert.Equal(app.Catalogo.Precio, una.GetProperty("items")[0].GetProperty("precio").GetDecimal());

        // Sin fecha: página de 2, y la siguiente continúa sin repetir.
        var p1 = await Get("/api/viajes?idOrigen=1&tamano=2&pagina=1");
        var p2 = await Get("/api/viajes?idOrigen=1&tamano=2&pagina=2");
        Assert.Equal(2, p1.GetProperty("items").GetArrayLength());
        Assert.True(p1.GetProperty("total").GetInt32() >= 3);
        Assert.Equal(p1.GetProperty("total").GetInt32(), p2.GetProperty("total").GetInt32());
        Assert.Equal((int)Math.Ceiling(p1.GetProperty("total").GetInt32() / 2.0), p1.GetProperty("paginas").GetInt32());
        var ids1 = p1.GetProperty("items").EnumerateArray().Select(v => v.GetProperty("idViaje").GetInt32());
        var ids2 = p2.GetProperty("items").EnumerateArray().Select(v => v.GetProperty("idViaje").GetInt32());
        Assert.Empty(ids1.Intersect(ids2));

        // El tamaño se limita a 50.
        Assert.Equal(50, (await Get("/api/viajes?tamano=500")).GetProperty("tamano").GetInt32());
    }

    [Fact]
    public async Task La_gestion_de_viajes_exige_VIAJES_PROGRAMAR_y_filtra_por_fecha()
    {
        var v = await Programar();
        var fecha = v.GetProperty("fechaSalida").GetString();
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Vendedor(3001).GetAsync("/api/viajes/gestion")).StatusCode);

        var r = await app.Admin().GetFromJsonAsync<JsonElement>($"/api/viajes/gestion?desde={fecha}&hasta={fecha}&estado=PROGRAMADO", Json);
        Assert.Contains(r.GetProperty("items").EnumerateArray(), x => x.GetProperty("idViaje").GetInt32() == v.GetProperty("idViaje").GetInt32());
    }

    [Fact]
    public async Task Cada_vendedor_ve_sus_ventas_y_VENTAS_VER_las_ve_todas()
    {
        var (venta, _) = await Vender(app.Vendedor(3101), "VS-1");
        var codigo = venta.GetProperty("boletos")[0].GetProperty("codigo").GetString()!;

        // Otro vendedor sin VENTAS_VER: no la ve.
        var otro = app.Cliente(3102, "vendedor3102", ["VENDEDOR"], ["VENTAS_CREAR", "VENTAS_EFECTIVO"]);
        var ajenas = await otro.GetFromJsonAsync<JsonElement>($"/api/ventas?q={codigo}", Json);
        Assert.Equal(0, ajenas.GetProperty("total").GetInt32());

        // Con VENTAS_VER (admin), la encuentra por el código del boleto.
        var todas = await app.Admin().GetFromJsonAsync<JsonElement>($"/api/ventas?q={codigo}", Json);
        Assert.Equal(1, todas.GetProperty("total").GetInt32());
        var fila = todas.GetProperty("items")[0];
        Assert.Equal(venta.GetProperty("idVenta").GetInt32(), fila.GetProperty("idVenta").GetInt32());
        Assert.Equal(1, fila.GetProperty("boletosVigentes").GetInt32());
    }

    [Fact]
    public async Task El_historial_de_boletos_es_del_usuario_y_se_pagina()
    {
        // Los 3 boletos son de la compra del usuario 3202; otro usuario (3201) no los ve.
        await Vender(app.Vendedor(3202), "HB-1", "HB-2", "HB-3");
        var hist = await app.Vendedor(3202).GetFromJsonAsync<JsonElement>("/api/boletos?tamano=2", Json);
        Assert.Equal(3, hist.GetProperty("total").GetInt32());
        Assert.Equal(2, hist.GetProperty("items").GetArrayLength());
        Assert.Equal(0, (await app.Pasajero(3201).GetFromJsonAsync<JsonElement>("/api/boletos", Json)).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Anular_exige_motivo_y_lo_guarda_en_cada_boleto()
    {
        var (venta, _) = await Vender(app.Vendedor(3301), "AM-1");
        var idVenta = venta.GetProperty("idVenta").GetInt32();

        var sinMotivo = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { });
        Assert.Equal(HttpStatusCode.BadRequest, sinMotivo.StatusCode);
        Assert.Contains("Indique el motivo de la anulación.", await sinMotivo.Content.ReadAsStringAsync());

        var r = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "  Viaje reprogramado por el cliente " });
        var b = (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("boletos")[0];
        Assert.Equal("ANULADO", b.GetProperty("estado").GetString());
        Assert.Equal("Viaje reprogramado por el cliente", b.GetProperty("motivoAnulacion").GetString());
    }

    [Fact]
    public async Task La_venta_trae_el_QR_de_cada_boleto_y_la_reserva_sus_segundos_restantes()
    {
        var v = await Programar();
        var r = await app.Vendedor(3401).PostAsJsonAsync("/api/reservas", Reserva(v.GetProperty("idViaje").GetInt32(), "QR-1"));
        var reserva = await r.Content.ReadFromJsonAsync<JsonElement>(Json);
        var segundos = reserva.GetProperty("segundosRestantes").GetInt32();
        Assert.InRange(segundos, 15 * 60 - 5, 15 * 60);

        var venta = await (await app.Vendedor(3401).PostAsync($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}/confirmar", null))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.StartsWith("data:image/png;base64,", venta.GetProperty("boletos")[0].GetProperty("qr").GetString());
        var confirmada = await app.Vendedor(3401).GetFromJsonAsync<JsonElement>($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}", Json);
        Assert.Equal(0, confirmada.GetProperty("segundosRestantes").GetInt32());
    }

    [Fact]
    public async Task Consultar_una_reserva_vencida_la_marca_EXPIRADA_aunque_el_proceso_no_haya_pasado()
    {
        var v = await Programar();
        var r = await (await app.Vendedor(3601).PostAsJsonAsync("/api/reservas", Reserva(v.GetProperty("idViaje").GetInt32(), "VX-1")))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var id = r.GetProperty("idReserva").GetInt32();
        await using (var cn = new MySqlConnector.MySqlConnection(VentasFactory.Conexion))
        {
            await cn.OpenAsync();
            await new MySqlConnector.MySqlCommand($"UPDATE reserva SET expira_en = NOW() - INTERVAL 1 SECOND WHERE id_reserva = {id}", cn).ExecuteNonQueryAsync();
        }

        var leida = await app.Vendedor(3601).GetFromJsonAsync<JsonElement>($"/api/reservas/{id}", Json);
        Assert.Equal("EXPIRADA", leida.GetProperty("estado").GetString());
        Assert.Equal(0, leida.GetProperty("segundosRestantes").GetInt32());
    }

    [Fact]
    public async Task Confirmar_en_ventanilla_exige_VENTAS_EFECTIVO_y_no_el_nombre_del_rol()
    {
        var v = await Programar();
        var sinPermiso = app.Cliente(3501, "vendedor3501", ["VENDEDOR"], ["VENTAS_CREAR"]);
        var r = await (await sinPermiso.PostAsJsonAsync("/api/reservas", Reserva(v.GetProperty("idViaje").GetInt32(), "EF-1")))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(HttpStatusCode.Forbidden, (await sinPermiso.PostAsync($"/api/reservas/{r.GetProperty("idReserva").GetInt32()}/confirmar", null)).StatusCode);

        var conPermiso = app.Cliente(3501, "cajero3501", ["CAJERO"], ["VENTAS_CREAR", "VENTAS_EFECTIVO"], sucursal: "Terminal Cochabamba");
        Assert.Equal(HttpStatusCode.OK, (await conPermiso.PostAsync($"/api/reservas/{r.GetProperty("idReserva").GetInt32()}/confirmar", null)).StatusCode);
    }

    // =====================================================================
    //  Ayudas
    // =====================================================================

    private async Task<JsonElement> Programar()
    {
        var r = await app.Admin().PostAsJsonAsync("/api/viajes", new { idHorario = 1, idBus = Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return await r.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    private Task<JsonElement> Get(string url) => app.Pasajero(3999).GetFromJsonAsync<JsonElement>(url, Json);

    private static object Reserva(int idViaje, params string[] docs) => new
    {
        idViaje,
        cliente = new { documento = $"CLI-{docs[0]}", nombres = "Cliente", apellidos = "Prueba" },
        asientos = docs.Select((d, i) => new { numero = i + 1, pasajero = new { documento = d, nombres = "Pasajero", apellidos = d } })
    };

    private async Task<(JsonElement Venta, int IdReserva)> Vender(HttpClient vendedor, params string[] docs)
    {
        var v = await Programar();
        var r = await vendedor.PostAsJsonAsync("/api/reservas", Reserva(v.GetProperty("idViaje").GetInt32(), docs));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var idReserva = (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idReserva").GetInt32();
        var c = await vendedor.PostAsync($"/api/reservas/{idReserva}/confirmar", null);
        Assert.Equal(HttpStatusCode.OK, c.StatusCode);
        return (await c.Content.ReadFromJsonAsync<JsonElement>(Json), idReserva);
    }
}
