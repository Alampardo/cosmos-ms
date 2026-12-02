using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Ventas.Tests.Infra;
using MySqlConnector;
using Xunit.Abstractions;

namespace Cosmos.Ventas.Tests;

/// <summary>
/// Pruebas contra MySQL real (XAMPP encendido). Cada prueba programa su propio viaje.
/// </summary>
[Collection(VentasCollection.Nombre)]
public class ConcurrenciaVentasTests(VentasFactory app, ITestOutputHelper salida)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    // =====================================================================
    //  BARRERA 1: SELECT ... FOR UPDATE
    // =====================================================================

    [Fact]
    public async Task Veinte_vendedores_reservan_el_mismo_asiento_a_la_vez_y_solo_uno_lo_consigue()
    {
        var idViaje = await ProgramarViaje();
        const int intentos = 20;

        var codigos = await EnSimultaneo(intentos, i =>
            app.Vendedor(100 + i).PostAsJsonAsync("/api/reservas", Reserva(idViaje, (5, $"P-{i}"))));

        Resumen(codigos);
        Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
        Assert.Equal(intentos - 1, codigos.Count(c => c == HttpStatusCode.Conflict));

        // En la base: el asiento está reservado por exactamente una reserva.
        Assert.Equal(1L, await Escalar($@"SELECT COUNT(*) FROM reserva_asiento ra
                                          JOIN reserva r ON r.id_reserva = ra.id_reserva
                                          WHERE r.id_viaje = {idViaje} AND ra.numero_asiento = 5"));
        Assert.Equal("RESERVADO", await Escalar($"SELECT estado FROM viaje_asiento WHERE id_viaje = {idViaje} AND numero = 5"));
    }

    [Fact]
    public async Task Reservas_cruzadas_que_comparten_un_asiento_no_se_interbloquean()
    {
        var idViaje = await ProgramarViaje();

        // Mitad pide (1,2) y mitad (2,1): sin ORDER BY en el FOR UPDATE esto provoca deadlocks.
        var codigos = await EnSimultaneo(12, i => app.Vendedor(200 + i).PostAsJsonAsync("/api/reservas",
            i % 2 == 0 ? Reserva(idViaje, (1, $"A-{i}"), (2, $"B-{i}"))
                       : Reserva(idViaje, (2, $"A-{i}"), (1, $"B-{i}"))));

        Resumen(codigos);
        Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
        Assert.All(codigos, c => Assert.True(c is HttpStatusCode.Created or HttpStatusCode.Conflict, $"Código inesperado {c}"));
    }

    [Fact]
    public async Task Confirmaciones_simultaneas_de_la_misma_reserva_emiten_una_sola_venta()
    {
        var idViaje = await ProgramarViaje();
        var reserva = await CrearReserva(app.Vendedor(300), Reserva(idViaje, (3, "C-1")));

        var respuestas = await EnSimultaneoRespuestas(10, _ =>
            app.Vendedor(300).PostAsync($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}/confirmar", null));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var idsVenta = new HashSet<int>();
        foreach (var r in respuestas)
            idsVenta.Add((await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idVenta").GetInt32());

        Assert.Single(idsVenta); // idempotente: todas devuelven la misma venta
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_viaje = {idViaje}"));
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM boleto WHERE id_viaje = {idViaje}"));
    }

    // =====================================================================
    //  BARRERA 2: índice único en el motor
    // =====================================================================

    [Fact]
    public async Task El_indice_unico_rechaza_un_segundo_boleto_vigente_aunque_se_salte_el_codigo()
    {
        var idViaje = await ProgramarViaje();
        var reserva = await CrearReserva(app.Vendedor(400), Reserva(idViaje, (4, "D-1")));
        var conf = await app.Vendedor(400).PostAsync($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}/confirmar", null);
        Assert.Equal(HttpStatusCode.OK, conf.StatusCode);

        // INSERT directo, sin pasar por la API: simula un error de programación o un script.
        const string insertar = @"INSERT INTO boleto (codigo, id_venta, id_viaje, id_viaje_asiento, numero_asiento,
                                                     id_pasajero, precio, id_tarifa, estado)
                                  SELECT @codigo, id_venta, id_viaje, id_viaje_asiento, numero_asiento,
                                         id_pasajero, precio, id_tarifa, @estado
                                  FROM boleto WHERE id_viaje = @viaje LIMIT 1";

        var ex = await Assert.ThrowsAsync<MySqlException>(() =>
            Ejecutar(insertar, ("@codigo", "DUP-VIG"), ("@estado", "VIGENTE"), ("@viaje", idViaje)));
        Assert.Equal(MySqlErrorCode.DuplicateKeyEntry, ex.ErrorCode);
        Assert.Contains("uq_boleto_asiento_vigente", ex.Message);
        salida.WriteLine($"MySQL rechazó el duplicado: {ex.Message}");

        // Un boleto ANULADO del mismo asiento sí se permite (no participa del índice).
        await Ejecutar(insertar, ("@codigo", "DUP-ANU"), ("@estado", "ANULADO"), ("@viaje", idViaje));
        Assert.Equal(2L, await Escalar($"SELECT COUNT(*) FROM boleto WHERE id_viaje = {idViaje}"));
    }

    // =====================================================================
    //  Flujo, precio y expiración
    // =====================================================================

    [Fact]
    public async Task La_venta_conserva_el_precio_cotizado_aunque_cambie_la_tarifa()
    {
        var idViaje = await ProgramarViaje();
        app.Catalogo.Precio = 120m;
        var reserva = await CrearReserva(app.Vendedor(500), Reserva(idViaje, (6, "E-1"), (7, "E-2")));
        Assert.Equal(240m, reserva.GetProperty("total").GetDecimal());

        app.Catalogo.Precio = 999m; // la tarifa cambia en Catálogo antes de confirmar
        try
        {
            var r = await app.Vendedor(500).PostAsync($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}/confirmar", null);
            var venta = await r.Content.ReadFromJsonAsync<JsonElement>(Json);

            Assert.Equal(240m, venta.GetProperty("total").GetDecimal());
            Assert.All(venta.GetProperty("boletos").EnumerateArray(), b => Assert.Equal(120m, b.GetProperty("precio").GetDecimal()));
            Assert.Equal("CLI-E-1", venta.GetProperty("cliente").GetProperty("documento").GetString()); // cliente ≠ pasajeros
            Assert.Equal("E-1,E-2", string.Join(",", venta.GetProperty("boletos").EnumerateArray()
                .Select(b => b.GetProperty("pasajero").GetProperty("documento").GetString())));

            var plano = await app.Vendedor(500).GetFromJsonAsync<JsonElement>($"/api/viajes/{idViaje}/asientos", Json);
            Assert.Equal(2, plano.GetProperty("vendidos").GetInt32());
        }
        finally { app.Catalogo.Precio = 120m; }
    }

    [Fact]
    public async Task Una_reserva_vencida_libera_sus_asientos_aunque_el_proceso_en_segundo_plano_no_haya_pasado()
    {
        var idViaje = await ProgramarViaje();
        var reserva = await CrearReserva(app.Vendedor(600), Reserva(idViaje, (8, "F-1")));
        var idReserva = reserva.GetProperty("idReserva").GetInt32();

        // Se adelanta el reloj de la reserva: venció hace un minuto.
        await Ejecutar($"UPDATE reserva SET expira_en = NOW() - INTERVAL 1 MINUTE WHERE id_reserva = {idReserva}");

        var plano = await app.Vendedor(600).GetFromJsonAsync<JsonElement>($"/api/viajes/{idViaje}/asientos", Json);
        var asiento8 = plano.GetProperty("asientos").EnumerateArray().Single(a => a.GetProperty("numero").GetInt32() == 8);
        Assert.Equal("LIBRE", asiento8.GetProperty("estado").GetString());
        Assert.Equal("EXPIRADA", await Escalar($"SELECT estado FROM reserva WHERE id_reserva = {idReserva}"));

        var conf = await app.Vendedor(600).PostAsync($"/api/reservas/{idReserva}/confirmar", null);
        Assert.Equal(HttpStatusCode.Conflict, conf.StatusCode);

        var otra = await app.Vendedor(601).PostAsJsonAsync("/api/reservas", Reserva(idViaje, (8, "F-2")));
        Assert.Equal(HttpStatusCode.Created, otra.StatusCode);
    }

    [Fact]
    public async Task Un_pasajero_no_puede_confirmar_sin_pagar()
    {
        var idViaje = await ProgramarViaje();
        var reserva = await CrearReserva(app.Pasajero(700), Reserva(idViaje, (1, "G-1")));
        var conf = await app.Pasajero(700).PostAsync($"/api/reservas/{reserva.GetProperty("idReserva").GetInt32()}/confirmar", null);
        Assert.Equal(HttpStatusCode.Forbidden, conf.StatusCode);
    }

    [Fact]
    public async Task Un_vendedor_sin_sucursal_no_puede_cobrar_en_efectivo()
    {
        var idViaje = await ProgramarViaje();
        var sinSucursal = app.Vendedor(710, sucursal: null);
        var reserva = await CrearReserva(sinSucursal, Reserva(idViaje, (1, "H-1")));
        var idReserva = reserva.GetProperty("idReserva").GetInt32();

        var conf = await sinSucursal.PostAsync($"/api/reservas/{idReserva}/confirmar", null);
        Assert.Equal(HttpStatusCode.BadRequest, conf.StatusCode);
        Assert.Contains("sucursal", await conf.Content.ReadAsStringAsync());
        // La reserva sigue pendiente: un vendedor con sucursal puede cobrarla.
        var ok = await app.Vendedor(711).PostAsync($"/api/reservas/{idReserva}/confirmar", null);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task Un_invitado_compra_con_limites_y_no_ve_reservas_ajenas()
    {
        var idViaje = await ProgramarViaje();
        var invitado = app.Invitado(-900);
        object ConCorreo(params (int, string)[] asientos) => new
        {
            idViaje,
            cliente = new { documento = $"CLI-{asientos[0].Item2}", nombres = "Cliente", apellidos = "Invitado", email = "invitado@correotecnoweb.com" },
            asientos = asientos.Select(a => new { numero = a.Item1, pasajero = new { documento = a.Item2, nombres = "P", apellidos = a.Item2 } })
        };

        // Más de 4 asientos, o sin correo: 400.
        var cinco = await invitado.PostAsJsonAsync("/api/reservas", ConCorreo((1, "I-1"), (2, "I-2"), (3, "I-3"), (4, "I-4"), (5, "I-5")));
        Assert.Equal(HttpStatusCode.BadRequest, cinco.StatusCode);
        var sinCorreo = await invitado.PostAsJsonAsync("/api/reservas", Reserva(idViaje, (1, "I-1")));
        Assert.Equal(HttpStatusCode.BadRequest, sinCorreo.StatusCode);

        var reserva = await CrearReserva(invitado, ConCorreo((1, "I-1"), (2, "I-2")));
        var idReserva = reserva.GetProperty("idReserva").GetInt32();
        // Una sola reserva pendiente a la vez.
        var otra = await invitado.PostAsJsonAsync("/api/reservas", ConCorreo((3, "I-3")));
        Assert.Equal(HttpStatusCode.Conflict, otra.StatusCode);
        // Otro invitado (otro id negativo) no la ve; tampoco puede cobrar en efectivo.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Invitado(-901).GetAsync($"/api/reservas/{idReserva}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await invitado.PostAsync($"/api/reservas/{idReserva}/confirmar", null)).StatusCode);
        // Cancelada la pendiente, puede reservar de nuevo.
        Assert.Equal(HttpStatusCode.NoContent, (await invitado.DeleteAsync($"/api/reservas/{idReserva}")).StatusCode);
        await CrearReserva(invitado, ConCorreo((3, "I-3")));
    }

    // =====================================================================
    //  Anulación, permisos y buses dados de baja
    // =====================================================================

    [Fact]
    public async Task Anular_libera_el_asiento_y_permite_venderlo_otra_vez()
    {
        var idViaje = await ProgramarViaje();
        var r1 = await CrearReserva(app.Vendedor(800), Reserva(idViaje, (2, "H-1")));
        var venta = await (await app.Vendedor(800).PostAsync(
            $"/api/reservas/{r1.GetProperty("idReserva").GetInt32()}/confirmar", null)).Content.ReadFromJsonAsync<JsonElement>(Json);
        var idVenta = venta.GetProperty("idVenta").GetInt32();

        // VENDEDOR no tiene VENTAS_ANULAR
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Vendedor(800).PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "Cambio de fecha del pasajero" })).StatusCode);

        var anulada = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "Cambio de fecha del pasajero" }); // sin idBoletos = todos
        Assert.Equal(HttpStatusCode.OK, anulada.StatusCode);
        var dto = await anulada.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("ANULADA", dto.GetProperty("estado").GetString());
        Assert.Equal("ANULADO", dto.GetProperty("boletos")[0].GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { motivo = "Cambio de fecha del pasajero" })).StatusCode);

        // El asiento vuelve a LIBRE y se vende de nuevo: el índice único admite el boleto ANULADO + uno VIGENTE.
        var r2 = await CrearReserva(app.Vendedor(801), Reserva(idViaje, (2, "H-2")));
        var conf = await app.Vendedor(801).PostAsync($"/api/reservas/{r2.GetProperty("idReserva").GetInt32()}/confirmar", null);
        Assert.Equal(HttpStatusCode.OK, conf.StatusCode);
        Assert.Equal("ANULADO,VIGENTE", await Escalar(
            $"SELECT GROUP_CONCAT(estado ORDER BY id_boleto) FROM boleto WHERE id_viaje = {idViaje} AND numero_asiento = 2"));
    }

    [Fact]
    public async Task Programar_viajes_exige_VIAJES_PROGRAMAR_y_no_CATALOGO_GESTIONAR()
    {
        var soloCatalogo = app.Cliente(900, "catalogo", ["ADMIN"], ["CATALOGO_GESTIONAR"]);
        var r = await soloCatalogo.PostAsJsonAsync("/api/viajes",
            new { idHorario = 1, idBus = Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
    }

    [Fact]
    public async Task Un_bus_dado_de_baja_no_se_ofrece_para_viajes_nuevos_pero_sus_viajes_siguen()
    {
        var idBus = Interlocked.Increment(ref _bus);
        var idViaje = await ProgramarViaje(idBus);

        app.Catalogo.BusesInactivos.Add(idBus); // Catálogo marca el bus inactivo
        try
        {
            var nuevo = await app.Admin().PostAsJsonAsync("/api/viajes", new { idHorario = 1, idBus, fechaSalida = app.NuevaFecha() });
            Assert.Equal(HttpStatusCode.BadRequest, nuevo.StatusCode);

            // El viaje ya programado usa su copia del plano: se puede seguir vendiendo.
            var plano = await app.Vendedor(950).GetFromJsonAsync<JsonElement>($"/api/viajes/{idViaje}/asientos", Json);
            Assert.Equal(8, plano.GetProperty("libres").GetInt32());
            await CrearReserva(app.Vendedor(950), Reserva(idViaje, (1, "I-1")));
        }
        finally { app.Catalogo.BusesInactivos.Remove(idBus); }
    }

    // =====================================================================
    //  Ayudas
    // =====================================================================

    private static int _bus; // buses 1..499 (EventosPagoTests usa 500+)

    private async Task<int> ProgramarViaje(int? idBus = null)
    {
        var r = await app.Admin().PostAsJsonAsync("/api/viajes",
            new { idHorario = 1, idBus = idBus ?? Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idViaje").GetInt32();
    }

    private static object Reserva(int idViaje, params (int Numero, string Doc)[] asientos) => new
    {
        idViaje,
        cliente = new { documento = $"CLI-{asientos[0].Doc}", nombres = "Cliente", apellidos = "Prueba" },
        asientos = asientos.Select(a => new
        {
            numero = a.Numero,
            pasajero = new { documento = a.Doc, nombres = "Pasajero", apellidos = a.Doc }
        })
    };

    private async Task<JsonElement> CrearReserva(HttpClient c, object body)
    {
        var r = await c.PostAsJsonAsync("/api/reservas", body);
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return await r.Content.ReadFromJsonAsync<JsonElement>(Json);
    }

    /// <summary>Lanza n peticiones que arrancan todas en el mismo instante (compuerta común).</summary>
    private static async Task<HttpResponseMessage[]> EnSimultaneoRespuestas(int n, Func<int, Task<HttpResponseMessage>> peticion)
    {
        var largada = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = Enumerable.Range(0, n).Select(i => Task.Run(async () =>
        {
            await largada.Task;
            return await peticion(i);
        })).ToArray();
        largada.SetResult();
        return await Task.WhenAll(tareas);
    }

    private static async Task<HttpStatusCode[]> EnSimultaneo(int n, Func<int, Task<HttpResponseMessage>> peticion) =>
        (await EnSimultaneoRespuestas(n, peticion)).Select(r => r.StatusCode).ToArray();

    private void Resumen(HttpStatusCode[] codigos) =>
        salida.WriteLine(string.Join(", ", codigos.GroupBy(c => c).Select(g => $"{(int)g.Key} x{g.Count()}")));

    private static async Task<object?> Escalar(string sql)
    {
        await using var cn = new MySqlConnection(VentasFactory.Conexion);
        await cn.OpenAsync();
        return await new MySqlCommand(sql, cn).ExecuteScalarAsync();
    }

    private static async Task Ejecutar(string sql, params (string, object)[] parametros)
    {
        await using var cn = new MySqlConnection(VentasFactory.Conexion);
        await cn.OpenAsync();
        var cmd = new MySqlCommand(sql, cn);
        foreach (var (n, v) in parametros) cmd.Parameters.AddWithValue(n, v);
        await cmd.ExecuteNonQueryAsync();
    }
}
