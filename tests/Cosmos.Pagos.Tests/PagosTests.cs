using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Pagos.Tests.Infra;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Cosmos.Pagos.Tests;

/// <summary>Pruebas contra MySQL real (XAMPP encendido) con la pasarela SIMULADA real.</summary>
public class PagosTests(PagosFactory app) : IClassFixture<PagosFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int _usuario = 100;

    // =====================================================================
    //  Seguridad del cobro
    // =====================================================================

    [Fact]
    public async Task El_monto_lo_dicta_Ventas_aunque_el_cliente_mande_otro()
    {
        var u = Interlocked.Increment(ref _usuario);
        var idReserva = app.Ventas.Nueva(u, precio: 120m, asientos: 2);

        var r = await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva, monto = 1, total = 1 });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var pago = await Leer(r);

        Assert.Equal(240m, pago.GetProperty("monto").GetDecimal());
        Assert.Equal("PENDIENTE", pago.GetProperty("estado").GetString());
        Assert.StartsWith("data:image/png;base64,", pago.GetProperty("qr").GetString());
        Assert.Contains("/pasarela-simulada/SIM-", pago.GetProperty("urlPasarela").GetString());
        // La pasarela recibió el mismo importe.
        Assert.Equal(240m, Convert.ToDecimal(await Escalar(
            $"SELECT monto FROM pasarela_simulada_transaccion WHERE identificador = '{pago.GetProperty("identificador").GetString()}'")));
    }

    [Fact]
    public async Task No_se_cobra_una_reserva_ajena_ni_una_que_no_esta_pendiente_ni_una_vencida()
    {
        var u = Interlocked.Increment(ref _usuario);
        var ajena = app.Ventas.Nueva(idDueno: 99999, precio: 50m);
        var confirmada = app.Ventas.Nueva(u, 50m, estado: "CONFIRMADA");
        var vencida = app.Ventas.Nueva(u, 50m, minutos: 0);

        Assert.Equal(HttpStatusCode.Forbidden, (await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva = ajena })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva = confirmada })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva = vencida })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva = 7777777 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonimo().PostAsJsonAsync("/api/pagos", new { idReserva = ajena })).StatusCode);
    }

    [Fact]
    public async Task Diez_pedidos_de_cobro_simultaneos_de_la_misma_reserva_generan_un_solo_pago()
    {
        var u = Interlocked.Increment(ref _usuario);
        var idReserva = app.Ventas.Nueva(u, 80m);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            Task.Run(() => app.Pasajero(u).PostAsJsonAsync("/api/pagos", new { idReserva }))));

        Assert.All(respuestas, r => Assert.True(r.IsSuccessStatusCode, r.StatusCode.ToString()));
        var ids = (await Task.WhenAll(respuestas.Select(Leer))).Select(p => p.GetProperty("idPago").GetInt32()).Distinct().ToList();
        Assert.Single(ids);
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM pago WHERE id_reserva = {idReserva}"));
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM pasarela_simulada_transaccion t JOIN pago p USING (identificador) WHERE p.id_reserva = {idReserva}"));
    }

    // =====================================================================
    //  No confiar en el aviso: verificar con la pasarela
    // =====================================================================

    [Fact]
    public async Task Un_aviso_falso_no_confirma_nada_porque_la_pasarela_dice_que_no_se_pago()
    {
        var (pago, _) = await NuevoPago(60m);
        var identificador = pago.GetProperty("identificador").GetString();

        var idTransaccion = pago.GetProperty("idTransaccion").GetString();

        // Cualquiera puede llamar al callback público. Con los datos correctos, solo dispara la verificación:
        // la pasarela dice que no se pagó y el pago sigue PENDIENTE.
        var aviso = await app.Anonimo().GetAsync($"/api/pasarela/callback?transaction_id={idTransaccion}&identificador={identificador}");
        Assert.Equal(HttpStatusCode.OK, aviso.StatusCode);
        Assert.Equal("PENDIENTE", (await Leer(aviso)).GetProperty("estado").GetString());

        // Con un transaction_id inventado o un identificador desconocido se descarta (200, sin pistas).
        var falso = await app.Anonimo().GetAsync($"/api/pasarela/callback?transaction_id=FALSO-123&identificador={identificador}");
        Assert.Equal("DESCARTADO", (await Leer(falso)).GetProperty("estado").GetString());
        var inexistente = await app.Anonimo().GetAsync("/api/pasarela/callback?identificador=NO-EXISTE");
        Assert.Equal(HttpStatusCode.OK, inexistente.StatusCode);
        Assert.Equal("DESCARTADO", (await Leer(inexistente)).GetProperty("estado").GetString());

        Assert.Equal("PENDIENTE", await EstadoPago(pago));
        Assert.Equal(0L, await Eventos(pago));
    }

    [Fact]
    public async Task Pago_exitoso_confirma_y_publica_un_solo_pago_confirmado_aunque_lleguen_muchos_avisos()
    {
        var (pago, u) = await NuevoPago(75m, asientos: 2);
        var idPago = pago.GetProperty("idPago").GetInt32();

        // El cliente paga en la pantalla de la pasarela: ella misma avisa al callback (aviso 1).
        var pantalla = await app.Anonimo().PostAsync($"{Ruta(pago)}/pagar", new FormUrlEncodedContent([new("monto", "150.00")]));
        Assert.Equal(HttpStatusCode.OK, pantalla.StatusCode);
        Assert.Contains("PAGADA", await pantalla.Content.ReadAsStringAsync());

        // Avisos repetidos + consultas del frontend, todos a la vez.
        var identificador = pago.GetProperty("identificador").GetString();
        await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => i % 2 == 0
            ? app.Anonimo().GetAsync($"/api/pasarela/callback?identificador={identificador}")
            : app.Pasajero(u).GetAsync($"/api/pagos/{idPago}"))));

        var final = await Leer(await app.Pasajero(u).GetAsync($"/api/pagos/{idPago}"));
        Assert.Equal("CONFIRMADO", final.GetProperty("estado").GetString());
        Assert.Equal(150m, final.GetProperty("montoAcreditado").GetDecimal());

        var eventos = await LeerEventos(pago);
        var confirmado = Assert.Single(eventos);
        Assert.Equal(Mensajeria.Eventos.PagoConfirmado, confirmado.Tipo);
        var datos = confirmado.DatosComo<PagoConfirmadoEvento>();
        Assert.Equal((idPago, 150m, pago.GetProperty("idReserva").GetInt32()), (datos.IdPago, datos.Monto, datos.IdReserva));
    }

    [Fact]
    public async Task Pago_rechazado_publica_pago_rechazado()
    {
        var (pago, u) = await NuevoPago(40m);

        Assert.Equal(HttpStatusCode.OK, (await app.Anonimo().PostAsync($"{Ruta(pago)}/rechazar", null)).StatusCode);

        var final = await Leer(await app.Pasajero(u).GetAsync($"/api/pagos/{pago.GetProperty("idPago").GetInt32()}"));
        Assert.Equal("RECHAZADO", final.GetProperty("estado").GetString());
        var e = Assert.Single(await LeerEventos(pago));
        Assert.Equal(Mensajeria.Eventos.PagoRechazado, e.Tipo);
        // Una vez rechazado, la pasarela no deja pagar ese cobro.
        await app.Anonimo().PostAsync($"{Ruta(pago)}/pagar", null);
        Assert.Equal("RECHAZADO", await EstadoPago(pago));
    }

    [Fact]
    public async Task Si_la_pasarela_acredita_otro_monto_se_rechaza_y_se_devuelve_lo_pagado()
    {
        var (pago, _) = await NuevoPago(100m, asientos: 1);

        await app.Anonimo().PostAsync($"{Ruta(pago)}/pagar", new FormUrlEncodedContent([new("monto", "10")]));

        Assert.Equal("RECHAZADO", await EstadoPago(pago));
        Assert.Equal(Mensajeria.Eventos.PagoRechazado, Assert.Single(await LeerEventos(pago)).Tipo);
        Assert.Equal("MONTO_INCORRECTO|10.00", await Escalar(
            $"SELECT CAST(CONCAT(motivo, '|', monto) AS CHAR) FROM devolucion WHERE id_pago = {pago.GetProperty("idPago").GetInt32()}"));
    }

    // =====================================================================
    //  Vencimiento, pago tardío y compensación
    // =====================================================================

    [Fact]
    public async Task Pago_tardio_se_confirma_Ventas_responde_venta_fallida_y_se_registra_una_sola_devolucion()
    {
        var (pago, u) = await NuevoPago(90m, asientos: 2);
        var idPago = pago.GetProperty("idPago").GetInt32();
        var idReserva = pago.GetProperty("idReserva").GetInt32();

        // Vence la reserva sin pago: la consulta periódica lo marca VENCIDO (sin evento: Ventas libera sola).
        await Ejecutar($"UPDATE pago SET fecha_expiracion = NOW() - INTERVAL 1 MINUTE WHERE id_pago = {idPago}");
        Assert.Equal("VENCIDO", (await Leer(await app.Pasajero(u).GetAsync($"/api/pagos/{idPago}"))).GetProperty("estado").GetString());
        Assert.Empty(await LeerEventos(pago));

        // El cliente paga igual el QR, tarde: el dinero entró, así que se confirma y se avisa a Ventas.
        await app.Anonimo().PostAsync($"{Ruta(pago)}/pagar", null);
        Assert.Equal("CONFIRMADO", await EstadoPago(pago));
        Assert.Equal(Mensajeria.Eventos.PagoConfirmado, Assert.Single(await LeerEventos(pago)).Tipo);

        // Ventas ya no puede emitir y publica venta.fallida (dos veces: entrega al menos una vez).
        var fallida = new VentaFallidaEvento(idReserva, idPago, 180m, "La reserva expiró a las 10:00; los asientos fueron liberados.");
        await Manejar(Mensajeria.Eventos.VentaFallida, fallida);
        await Manejar(Mensajeria.Eventos.VentaFallida, fallida);

        var final = await Leer(await app.Pasajero(u).GetAsync($"/api/pagos/{idPago}"));
        Assert.Equal("DEVUELTO", final.GetProperty("estado").GetString());
        var dev = Assert.Single(final.GetProperty("devoluciones").EnumerateArray());
        Assert.Equal(180m, dev.GetProperty("monto").GetDecimal());
        Assert.Equal("VENTA_FALLIDA", dev.GetProperty("motivo").GetString());
        Assert.Equal("PENDIENTE", dev.GetProperty("estado").GetString());
        Assert.Equal(180m, final.GetProperty("montoDevuelto").GetDecimal());
    }

    [Fact]
    public async Task Anular_boletos_pagados_registra_devoluciones_parciales_sin_pasar_del_total()
    {
        var (pago, u) = await NuevoPago(50m, asientos: 3);
        var idPago = pago.GetProperty("idPago").GetInt32();
        var idReserva = pago.GetProperty("idReserva").GetInt32();
        await app.Anonimo().PostAsync($"{Ruta(pago)}/pagar", null);
        Assert.Equal("CONFIRMADO", await EstadoPago(pago));

        BoletoAnuladoInfo B(int id) => new(id, $"CSM-{id}", (short)id, 50m);
        var primera = new BoletosAnuladosEvento(900, idReserva, idPago, [B(1)], 50m, "admin");
        await Manejar(Mensajeria.Eventos.BoletosAnulados, primera);
        await Manejar(Mensajeria.Eventos.BoletosAnulados, primera); // repetido: no duplica
        Assert.Equal("CONFIRMADO", await EstadoPago(pago));       // quedan 2 boletos vigentes

        await Manejar(Mensajeria.Eventos.BoletosAnulados, new BoletosAnuladosEvento(900, idReserva, idPago, [B(2), B(3)], 100m, "admin"));
        Assert.Equal("DEVUELTO", await EstadoPago(pago));
        // Un evento que pidiera más de lo acreditado no registra nada.
        await Manejar(Mensajeria.Eventos.BoletosAnulados, new BoletosAnuladosEvento(900, idReserva, idPago, [B(4)], 50m, "admin"));
        Assert.Equal("2|150.00", await Escalar($"SELECT CAST(CONCAT(COUNT(*), '|', SUM(monto)) AS CHAR) FROM devolucion WHERE id_pago = {idPago}"));

        // Gestión de devoluciones: solo con PAGOS_GESTIONAR.
        var idDev = Convert.ToInt32(await Escalar($"SELECT MIN(id_devolucion) FROM devolucion WHERE id_pago = {idPago}"));
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Pasajero(u).PostAsync($"/api/devoluciones/{idDev}/procesar", null)).StatusCode);
        var procesada = await app.Gestor().PostAsync($"/api/devoluciones/{idDev}/procesar", null);
        Assert.Equal("PROCESADA", (await Leer(procesada)).GetProperty("estado").GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await app.Gestor().PostAsync($"/api/devoluciones/{idDev}/procesar", null)).StatusCode);
    }

    [Fact]
    public async Task La_anulacion_de_una_venta_en_efectivo_no_registra_devoluciones()
    {
        // Ventas publica la anulación de toda venta (Reportes la necesita); sin pago, se devolvió en caja.
        var antes = Convert.ToInt32(await Escalar("SELECT COUNT(*) FROM devolucion"));
        var evento = new BoletosAnuladosEvento(901, 901, null, [new BoletoAnuladoInfo(1, "CSM-EF1", 1, 80m)], 80m, "admin", "En caja", DateTime.Now);
        await Manejar(Mensajeria.Eventos.BoletosAnulados, evento);
        Assert.Equal(antes, Convert.ToInt32(await Escalar("SELECT COUNT(*) FROM devolucion")));
    }

    [Fact]
    public async Task El_publicador_puede_leer_los_pendientes_del_outbox_con_EF()
    {
        var (pago, _) = await NuevoPago(20m);
        await app.Anonimo().PostAsync($"{Ruta(pago)}/rechazar", null);

        // Misma consulta que PublicadorOutbox (mapeo de mensaje_saliente incluido el id del evento).
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<Cosmos.Pagos.Data.PagosDbContext>();
        var pendientes = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            db.Set<MensajeSaliente>().Where(m => m.FechaEnvio == null).OrderBy(m => m.IdMensaje));
        var m = pendientes.Last();
        Assert.True(Guid.TryParse(m.IdEvento, out _));
        Assert.Equal(Mensajeria.Eventos.PagoRechazado, m.Tipo);
    }

    [Fact]
    public async Task Un_usuario_no_ve_pagos_ajenos_y_el_gestor_si()
    {
        var (pago, _) = await NuevoPago(30m);
        var idPago = pago.GetProperty("idPago").GetInt32();
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Pasajero(Interlocked.Increment(ref _usuario)).GetAsync($"/api/pagos/{idPago}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.Gestor().GetAsync($"/api/pagos/{idPago}")).StatusCode);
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
        return (await Leer(r), u);
    }

    /// <summary>Ruta relativa de la pantalla simulada del pago.</summary>
    private static string Ruta(JsonElement pago) => new Uri(pago.GetProperty("urlPasarela").GetString()!).AbsolutePath;

    private async Task Manejar<T>(string tipo, T datos)
    {
        var sobre = Sobre.Leer(System.Text.Encoding.UTF8.GetBytes(Sobre.Crear(tipo, "pruebas", datos).Serializar()))!;
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetServices<IManejadorEvento>().Single(m => m.Tipo == tipo).ManejarAsync(sobre, CancellationToken.None);
    }

    private static async Task<JsonElement> Leer(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>(Json);

    private static async Task<string?> EstadoPago(JsonElement pago) =>
        (string?)await Escalar($"SELECT estado FROM pago WHERE id_pago = {pago.GetProperty("idPago").GetInt32()}");

    private static async Task<long> Eventos(JsonElement pago) => (await LeerEventos(pago)).Count;

    private static async Task<List<Sobre>> LeerEventos(JsonElement pago)
    {
        await using var cn = new MySqlConnection(PagosFactory.Conexion);
        await cn.OpenAsync();
        var cmd = new MySqlCommand($"SELECT contenido FROM mensaje_saliente WHERE contenido LIKE '%\"idPago\":{pago.GetProperty("idPago").GetInt32()},%' ORDER BY id_mensaje", cn);
        var lista = new List<Sobre>();
        await using var dr = await cmd.ExecuteReaderAsync();
        while (await dr.ReadAsync()) lista.Add(Sobre.Leer(System.Text.Encoding.UTF8.GetBytes(dr.GetString(0)))!);
        return lista;
    }

    private static async Task<object?> Escalar(string sql)
    {
        await using var cn = new MySqlConnection(PagosFactory.Conexion);
        await cn.OpenAsync();
        return await new MySqlCommand(sql, cn).ExecuteScalarAsync();
    }

    private static async Task Ejecutar(string sql)
    {
        await using var cn = new MySqlConnection(PagosFactory.Conexion);
        await cn.OpenAsync();
        await new MySqlCommand(sql, cn).ExecuteNonQueryAsync();
    }
}
