using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Ventas.Tests.Infra;
using MySqlConnector;

namespace Cosmos.Ventas.Tests;

/// <summary>HU32: reprogramar un boleto vigente a otro viaje de la misma ruta y tipo de servicio.</summary>
[Collection(VentasCollection.Nombre)]
public class ReprogramacionTests(VentasFactory app)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static int _bus = 3000; // ConcurrenciaVentasTests 1..499, EventosPagoTests 500+, ConsultasTests 2000+
    private const string Motivo = "El pasajero cambió la fecha de viaje";

    [Fact]
    public async Task Reprogramar_traslada_el_boleto_conserva_el_original_y_libera_su_asiento()
    {
        var (viajeA, viajeB) = (await ProgramarViaje(), await ProgramarViaje());
        var (idVenta, original) = await Vender(viajeA, 3, "R-1");

        var r = await app.Admin().PostAsJsonAsync($"/api/boletos/{original.Id}/reprogramar",
            new { idViaje = viajeB, numeroAsiento = 5, motivo = Motivo });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var venta = await r.Content.ReadFromJsonAsync<JsonElement>(Json);

        var boletos = venta.GetProperty("boletos").EnumerateArray().ToList();
        Assert.Equal(2, boletos.Count);
        var viejo = boletos.Single(b => b.GetProperty("idBoleto").GetInt32() == original.Id);
        var nuevo = boletos.Single(b => b.GetProperty("idBoleto").GetInt32() != original.Id);
        Assert.Equal("REPROGRAMADO", viejo.GetProperty("estado").GetString());
        Assert.Equal(Motivo, viejo.GetProperty("motivoReprogramacion").GetString());
        Assert.Equal("VIGENTE", nuevo.GetProperty("estado").GetString());
        Assert.Equal(original.Id, nuevo.GetProperty("idBoletoOrigen").GetInt32());
        Assert.Equal(viajeB, nuevo.GetProperty("viaje").GetProperty("idViaje").GetInt32());
        Assert.Equal(5, nuevo.GetProperty("numeroAsiento").GetInt32());
        Assert.Equal(viejo.GetProperty("precio").GetDecimal(), nuevo.GetProperty("precio").GetDecimal());
        Assert.Equal("CONFIRMADA", venta.GetProperty("estado").GetString());

        // Asientos: el original queda libre y el nuevo vendido.
        Assert.Equal("LIBRE", await Escalar($"SELECT estado FROM viaje_asiento WHERE id_viaje = {viajeA} AND numero = 3"));
        Assert.Equal("VENDIDO", await Escalar($"SELECT estado FROM viaje_asiento WHERE id_viaje = {viajeB} AND numero = 5"));

        // Evento para Reportes en el outbox, en la misma transacción.
        Assert.Equal(1L, await Escalar($@"SELECT COUNT(*) FROM mensaje_saliente
                                          WHERE tipo = 'venta.boleto-reprogramado' AND contenido LIKE '%{original.Codigo}%'"));

        // El asiento original se puede volver a vender, y el boleto no se reprograma dos veces.
        await Vender(viajeA, 3, "R-1b");
        var otraVez = await app.Admin().PostAsJsonAsync($"/api/boletos/{original.Id}/reprogramar",
            new { idViaje = viajeB, numeroAsiento = 6, motivo = Motivo });
        Assert.Equal(HttpStatusCode.Conflict, otraVez.StatusCode);
        _ = idVenta;
    }

    [Fact]
    public async Task Reprogramar_valida_asiento_viaje_tipo_de_servicio_motivo_y_permiso()
    {
        var (viajeA, viajeB) = (await ProgramarViaje(), await ProgramarViaje());
        var (_, original) = await Vender(viajeA, 1, "R-2");
        await Vender(viajeB, 4, "R-2-otro");

        async Task<HttpStatusCode> Intentar(HttpClient c, object body) =>
            (await c.PostAsJsonAsync($"/api/boletos/{original.Id}/reprogramar", body)).StatusCode;

        Assert.Equal(HttpStatusCode.Conflict, await Intentar(app.Admin(), new { idViaje = viajeB, numeroAsiento = 4, motivo = Motivo }));   // ocupado
        Assert.Equal(HttpStatusCode.BadRequest, await Intentar(app.Admin(), new { idViaje = viajeA, numeroAsiento = 2, motivo = Motivo })); // mismo viaje
        Assert.Equal(HttpStatusCode.NotFound, await Intentar(app.Admin(), new { idViaje = viajeB, numeroAsiento = 99, motivo = Motivo }));  // no existe
        Assert.Equal(HttpStatusCode.BadRequest, await Intentar(app.Admin(), new { idViaje = viajeB, numeroAsiento = 2 }));                  // sin motivo
        Assert.Equal(HttpStatusCode.Forbidden, await Intentar(app.Vendedor(3100), new { idViaje = viajeB, numeroAsiento = 2, motivo = Motivo }));

        var idSemicama = Interlocked.Increment(ref _bus);
        app.Catalogo.BusesSemicama.Add(idSemicama);
        try
        {
            var viajeSemicama = await ProgramarViaje(idSemicama);
            Assert.Equal(HttpStatusCode.BadRequest, await Intentar(app.Admin(), new { idViaje = viajeSemicama, numeroAsiento = 2, motivo = Motivo }));
        }
        finally { app.Catalogo.BusesSemicama.Remove(idSemicama); }

        // Nada cambió: el boleto sigue vigente en su asiento.
        Assert.Equal("VIGENTE", await Escalar($"SELECT estado FROM boleto WHERE id_boleto = {original.Id}"));
    }

    [Fact]
    public async Task El_boleto_nuevo_se_puede_anular_y_el_reprogramado_no()
    {
        var (viajeA, viajeB) = (await ProgramarViaje(), await ProgramarViaje());
        var (idVenta, original) = await Vender(viajeA, 2, "R-3");
        var venta = await (await app.Admin().PostAsJsonAsync($"/api/boletos/{original.Id}/reprogramar",
            new { idViaje = viajeB, numeroAsiento = 7, motivo = Motivo })).Content.ReadFromJsonAsync<JsonElement>(Json);
        var idNuevo = venta.GetProperty("boletos").EnumerateArray()
            .Single(b => b.GetProperty("estado").GetString() == "VIGENTE").GetProperty("idBoleto").GetInt32();

        var reprogramado = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "Anulación de prueba", idBoletos = new[] { original.Id } });
        Assert.Equal(HttpStatusCode.Conflict, reprogramado.StatusCode);

        var r = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "Anulación de prueba", idBoletos = new[] { idNuevo } });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("ANULADA", (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("estado").GetString());
        Assert.Equal("LIBRE", await Escalar($"SELECT estado FROM viaje_asiento WHERE id_viaje = {viajeB} AND numero = 7"));
    }

    [Fact]
    public async Task Ocho_reprogramaciones_simultaneas_del_mismo_boleto_dejan_una_sola()
    {
        var (viajeA, viajeB) = (await ProgramarViaje(), await ProgramarViaje());
        var (_, original) = await Vender(viajeA, 8, "R-4");

        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            await largada.Task;
            return (await app.Admin().PostAsJsonAsync($"/api/boletos/{original.Id}/reprogramar",
                new { idViaje = viajeB, numeroAsiento = (short)(i + 1), motivo = Motivo })).StatusCode;
        })).ToArray();
        largada.SetResult();
        var codigos = await Task.WhenAll(tareas);

        Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.OK));
        Assert.All(codigos, c => Assert.True(c is HttpStatusCode.OK or HttpStatusCode.Conflict, $"Código inesperado {c}"));
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM boleto WHERE id_boleto_origen = {original.Id}"));
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM viaje_asiento WHERE id_viaje = {viajeB} AND estado = 'VENDIDO'"));
    }

    // ------------------------------------------------------------------ ayudas

    private async Task<int> ProgramarViaje(int? idBus = null)
    {
        var r = await app.Admin().PostAsJsonAsync("/api/viajes",
            new { idHorario = 1, idBus = idBus ?? Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idViaje").GetInt32();
    }

    /// <summary>Venta en ventanilla de un asiento; devuelve la venta y su boleto.</summary>
    private async Task<(int IdVenta, (int Id, string Codigo) Boleto)> Vender(int idViaje, int numero, string doc)
    {
        var reserva = await app.Admin().PostAsJsonAsync("/api/reservas", new
        {
            idViaje,
            cliente = new { documento = $"CLI-{doc}", nombres = "Cliente", apellidos = "Prueba" },
            asientos = new[] { new { numero, pasajero = new { documento = doc, nombres = "Pasajero", apellidos = doc } } }
        });
        Assert.Equal(HttpStatusCode.Created, reserva.StatusCode);
        var idReserva = (await reserva.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idReserva").GetInt32();
        var venta = await (await app.Admin().PostAsync($"/api/reservas/{idReserva}/confirmar", null)).Content.ReadFromJsonAsync<JsonElement>(Json);
        var b = venta.GetProperty("boletos")[0];
        return (venta.GetProperty("idVenta").GetInt32(), (b.GetProperty("idBoleto").GetInt32(), b.GetProperty("codigo").GetString()!));
    }

    private static async Task<object?> Escalar(string sql)
    {
        await using var cn = new MySqlConnection(VentasFactory.Conexion);
        await cn.OpenAsync();
        return await new MySqlCommand(sql, cn).ExecuteScalarAsync();
    }
}
