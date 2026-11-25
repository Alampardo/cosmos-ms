using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Ventas.Tests.Infra;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;

namespace Cosmos.Ventas.Tests;

/// <summary>
/// Lado Ventas del SAGA. Los manejadores de pago.confirmado / pago.rechazado se invocan como lo hace el
/// consumidor de RabbitMQ (mismo DI, mismo sobre). Lo que Ventas publica se verifica en mensaje_saliente.
/// </summary>
[Collection(VentasCollection.Nombre)]
public class EventosPagoTests(VentasFactory app)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    private static int _bus = 500;
    private static int _pago = 5000;

    [Fact]
    public async Task Pago_confirmado_emite_la_venta_y_el_evento_repetido_no_duplica_boletos()
    {
        var (idReserva, total) = await NuevaReserva(app.Pasajero(1001), (1, "PC-1"), (2, "PC-2"));
        var evento = Confirmado(idReserva, total);

        await Manejar(Eventos.PagoConfirmado, evento);
        await Manejar(Eventos.PagoConfirmado, evento);                 // RabbitMQ lo reentrega
        await Manejar(Eventos.PagoConfirmado, evento with { });        // mismo pago, otro IdEvento

        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Equal(2L, await Escalar($"SELECT COUNT(*) FROM boleto b JOIN venta v USING (id_venta) WHERE v.id_reserva = {idReserva}"));
        Assert.Equal($"PAGOS|{evento.IdPago}", await Escalar($"SELECT CONCAT(origen_confirmacion, '|', id_pago) FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Equal("CONFIRMADA", await Escalar($"SELECT estado FROM reserva WHERE id_reserva = {idReserva}"));
        Assert.Equal(0L, await ContarEventos(Eventos.VentaFallida, evento.IdPago));
    }

    [Fact]
    public async Task Diez_entregas_simultaneas_del_mismo_pago_confirmado_emiten_una_sola_venta()
    {
        var (idReserva, total) = await NuevaReserva(app.Pasajero(1002), (3, "PS-1"));
        var evento = Confirmado(idReserva, total);

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Task.Run(() => Manejar(Eventos.PagoConfirmado, evento))));

        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM boleto b JOIN venta v USING (id_venta) WHERE v.id_reserva = {idReserva}"));
    }

    [Fact]
    public async Task Pago_que_llega_despues_de_expirar_la_reserva_publica_venta_fallida_y_libera_los_asientos()
    {
        var (idReserva, total) = await NuevaReserva(app.Pasajero(1003), (4, "PT-1"));
        await Ejecutar($"UPDATE reserva SET expira_en = NOW() - INTERVAL 1 MINUTE WHERE id_reserva = {idReserva}");
        var evento = Confirmado(idReserva, total);

        await Manejar(Eventos.PagoConfirmado, evento);

        Assert.Equal(0L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Equal("EXPIRADA", await Escalar($"SELECT estado FROM reserva WHERE id_reserva = {idReserva}"));
        Assert.Equal(0L, await Escalar($"SELECT COUNT(*) FROM viaje_asiento WHERE id_reserva = {idReserva}"));
        var fallida = await UltimoEvento(Eventos.VentaFallida, evento.IdPago);
        Assert.Equal(idReserva, fallida.GetProperty("idReserva").GetInt32());
        Assert.Equal(total, fallida.GetProperty("monto").GetDecimal());
        Assert.Contains("expiró", fallida.GetProperty("motivo").GetString());

        // Repetido: vuelve a pedir la devolución (Pagos la deduplica por pago), nunca emite boletos.
        await Manejar(Eventos.PagoConfirmado, evento);
        Assert.Equal(0L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_reserva = {idReserva}"));
    }

    [Fact]
    public async Task Pago_por_un_monto_distinto_al_de_la_reserva_no_emite_y_pide_la_devolucion()
    {
        var (idReserva, total) = await NuevaReserva(app.Pasajero(1004), (5, "PM-1"));
        var evento = Confirmado(idReserva, total - 1m);

        await Manejar(Eventos.PagoConfirmado, evento);

        Assert.Equal(0L, await Escalar($"SELECT COUNT(*) FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Equal(1L, await ContarEventos(Eventos.VentaFallida, evento.IdPago));
    }

    [Fact]
    public async Task Un_segundo_pago_de_una_reserva_ya_vendida_se_devuelve()
    {
        var (idReserva, total) = await NuevaReserva(app.Vendedor(1005), (6, "PD-1"));
        Assert.Equal(HttpStatusCode.OK, (await app.Vendedor(1005).PostAsync($"/api/reservas/{idReserva}/confirmar", null)).StatusCode);

        var evento = Confirmado(idReserva, total); // llega además un cobro en línea de la misma reserva
        await Manejar(Eventos.PagoConfirmado, evento);

        Assert.Equal("DIRECTA", await Escalar($"SELECT origen_confirmacion FROM venta WHERE id_reserva = {idReserva}"));
        Assert.Contains("ya fue vendida", (await UltimoEvento(Eventos.VentaFallida, evento.IdPago)).GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task Pago_rechazado_cancela_la_reserva_y_libera_los_asientos()
    {
        var (idReserva, _) = await NuevaReserva(app.Pasajero(1006), (7, "PR-1"), (8, "PR-2"));
        var evento = new PagoRechazadoEvento(idReserva, Interlocked.Increment(ref _pago), "Fondos insuficientes");

        await Manejar(Eventos.PagoRechazado, evento);
        await Manejar(Eventos.PagoRechazado, evento); // repetido: no falla

        Assert.Equal("CANCELADA", await Escalar($"SELECT estado FROM reserva WHERE id_reserva = {idReserva}"));
        Assert.Equal(0L, await Escalar($"SELECT COUNT(*) FROM viaje_asiento WHERE id_reserva = {idReserva}"));
    }

    [Fact]
    public async Task Anular_boletos_publica_el_evento_con_el_pago_o_sin_pago_si_fue_en_efectivo()
    {
        // Venta cobrada por Pagos: 2 boletos, se anula 1.
        var (idReserva, total) = await NuevaReserva(app.Pasajero(1007), (1, "PA-1"), (2, "PA-2"));
        var pago = Confirmado(idReserva, total);
        await Manejar(Eventos.PagoConfirmado, pago);
        var idVenta = Convert.ToInt32(await Escalar($"SELECT id_venta FROM venta WHERE id_reserva = {idReserva}"));
        var idBoleto = Convert.ToInt32(await Escalar($"SELECT MIN(id_boleto) FROM boleto WHERE id_venta = {idVenta}"));

        var r = await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta}/anular", new { idBoletos = new[] { idBoleto }, motivo = "El pasajero no viaja" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);

        var anulados = await UltimoEvento(Eventos.BoletosAnulados, pago.IdPago);
        Assert.Equal(idVenta, anulados.GetProperty("idVenta").GetInt32());
        Assert.Equal(total / 2, anulados.GetProperty("montoDevolver").GetDecimal());
        Assert.Equal(idBoleto, anulados.GetProperty("boletos")[0].GetProperty("idBoleto").GetInt32());

        // Venta de ventanilla (efectivo): también publica (Reportes la descuenta), pero sin pago: Pagos no devuelve nada.
        var (idReserva2, _) = await NuevaReserva(app.Vendedor(1008), (3, "PA-3"));
        var venta2 = await (await app.Vendedor(1008).PostAsync($"/api/reservas/{idReserva2}/confirmar", null))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var idVenta2 = venta2.GetProperty("idVenta").GetInt32();
        Assert.Equal(HttpStatusCode.OK, (await app.Admin().PostAsJsonAsync($"/api/ventas/{idVenta2}/anular", new { motivo = "Cambio de fecha del pasajero" })).StatusCode);
        var efectivo = await EventoDeVenta(Eventos.BoletosAnulados, idVenta2);
        Assert.Equal(JsonValueKind.Null, efectivo.GetProperty("idPago").ValueKind);
        Assert.Equal("Cambio de fecha del pasajero", efectivo.GetProperty("motivo").GetString());
    }

    [Fact]
    public async Task Confirmar_publica_los_boletos_emitidos_con_canal_sucursal_y_datos_del_viaje()
    {
        // Ventanilla: vendedor con sucursal en el token.
        var cajero = app.Cliente(1101, "cajero1101", ["VENDEDOR"], ["VENTAS_CREAR", "VENTAS_EFECTIVO"], sucursal: "Terminal Bimodal Santa Cruz");
        var (idReserva, total) = await NuevaReserva(cajero, (1, "BE-1"), (2, "BE-2"));
        var venta = await (await cajero.PostAsync($"/api/reservas/{idReserva}/confirmar", null)).Content.ReadFromJsonAsync<JsonElement>(Json);
        var e = await EventoDeVenta(Eventos.BoletosEmitidos, venta.GetProperty("idVenta").GetInt32());
        Assert.Equal("VENTANILLA", e.GetProperty("canal").GetString());
        Assert.Equal("Terminal Bimodal Santa Cruz", e.GetProperty("sucursal").GetString());
        Assert.Equal("cajero1101", e.GetProperty("usernameVendedor").GetString());
        Assert.Equal(total, e.GetProperty("total").GetDecimal());
        Assert.Equal(2, e.GetProperty("boletos").GetArrayLength());
        Assert.True(e.GetProperty("boletos")[0].GetProperty("idBoleto").GetInt32() > 0); // ids ya asignados
        Assert.Equal("Cochabamba", e.GetProperty("viaje").GetProperty("destino").GetString());
        Assert.Equal(venta.GetProperty("viaje").GetProperty("idViaje").GetInt32(), e.GetProperty("viaje").GetProperty("idViaje").GetInt32());

        // En línea (pago.confirmado): canal EN_LINEA, sin sucursal, con el id del pago.
        var (idReserva2, total2) = await NuevaReserva(app.Pasajero(1102), (3, "BE-3"));
        var pago = Confirmado(idReserva2, total2);
        await Manejar(Eventos.PagoConfirmado, pago);
        var idVenta2 = Convert.ToInt32(await Escalar($"SELECT id_venta FROM venta WHERE id_reserva = {idReserva2}"));
        var e2 = await EventoDeVenta(Eventos.BoletosEmitidos, idVenta2);
        Assert.Equal("EN_LINEA", e2.GetProperty("canal").GetString());
        Assert.Equal(JsonValueKind.Null, e2.GetProperty("sucursal").ValueKind);
        Assert.Equal(pago.IdPago, e2.GetProperty("idPago").GetInt32());

        // Repetir pago.confirmado no emite de nuevo (idempotente): un solo evento de emisión por venta.
        await Manejar(Eventos.PagoConfirmado, pago);
        Assert.Equal(1L, await Escalar($"SELECT COUNT(*) FROM mensaje_saliente WHERE tipo = '{Eventos.BoletosEmitidos}' AND contenido LIKE '%\"idVenta\":{idVenta2},%'"));
    }

    [Fact]
    public async Task Programar_un_viaje_publica_viaje_programado_con_su_capacidad()
    {
        var (idReserva, _) = await NuevaReserva(app.Pasajero(1201), (1, "VP-1"));
        var idViaje = Convert.ToInt32(await Escalar($"SELECT id_viaje FROM reserva WHERE id_reserva = {idReserva}"));
        var contenido = (string?)await Escalar(
            $"SELECT contenido FROM mensaje_saliente WHERE tipo = '{Eventos.ViajeProgramado}' AND contenido LIKE '%\"idViaje\":{idViaje},%'");
        Assert.NotNull(contenido);
        var datos = JsonDocument.Parse(contenido!).RootElement.GetProperty("datos");
        Assert.Equal(8, datos.GetProperty("totalAsientos").GetInt32()); // plano del CatalogoFalso
        Assert.Equal("Santa Cruz de la Sierra", datos.GetProperty("viaje").GetProperty("origen").GetString());
    }

    private static async Task<JsonElement> EventoDeVenta(string tipo, int idVenta)
    {
        var contenido = (string?)await Escalar(
            $"SELECT contenido FROM mensaje_saliente WHERE tipo = '{tipo}' AND contenido LIKE '%\"idVenta\":{idVenta},%' ORDER BY id_mensaje DESC LIMIT 1");
        Assert.NotNull(contenido);
        return JsonDocument.Parse(contenido!).RootElement.GetProperty("datos");
    }

    // =====================================================================
    //  Ayudas
    // =====================================================================

    private static PagoConfirmadoEvento Confirmado(int idReserva, decimal monto) =>
        new(idReserva, Interlocked.Increment(ref _pago), monto, "BOB", DateTime.Now, "SIMULADA", "SIM-TEST");

    /// <summary>Igual que ConsumidorEventos: un scope nuevo, el manejador del tipo, el sobre deserializado.</summary>
    private async Task Manejar<T>(string tipo, T datos)
    {
        var sobre = Sobre.Leer(System.Text.Encoding.UTF8.GetBytes(Sobre.Crear(tipo, "pruebas", datos).Serializar()))!;
        using var scope = app.Services.CreateScope();
        var manejador = scope.ServiceProvider.GetServices<IManejadorEvento>().Single(m => m.Tipo == tipo);
        await manejador.ManejarAsync(sobre, CancellationToken.None);
    }

    private async Task<(int IdReserva, decimal Total)> NuevaReserva(HttpClient c, params (int Numero, string Doc)[] asientos)
    {
        var v = await app.Admin().PostAsJsonAsync("/api/viajes",
            new { idHorario = 1, idBus = Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Created, v.StatusCode);
        var idViaje = (await v.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idViaje").GetInt32();

        var r = await c.PostAsJsonAsync("/api/reservas", new
        {
            idViaje,
            cliente = new { documento = $"CLI-{asientos[0].Doc}", nombres = "Cliente", apellidos = "Prueba" },
            asientos = asientos.Select(a => new { numero = a.Numero, pasajero = new { documento = a.Doc, nombres = "Pasajero", apellidos = a.Doc } })
        });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var dto = await r.Content.ReadFromJsonAsync<JsonElement>(Json);
        return (dto.GetProperty("idReserva").GetInt32(), dto.GetProperty("total").GetDecimal());
    }

    private static async Task<long> ContarEventos(string tipo, int idPago) =>
        Convert.ToInt64(await Escalar($"SELECT COUNT(*) FROM mensaje_saliente WHERE tipo = '{tipo}' AND contenido LIKE '%\"idPago\":{idPago},%'"));

    private static async Task<JsonElement> UltimoEvento(string tipo, int idPago)
    {
        var contenido = (string?)await Escalar(
            $"SELECT contenido FROM mensaje_saliente WHERE tipo = '{tipo}' AND contenido LIKE '%\"idPago\":{idPago},%' ORDER BY id_mensaje DESC LIMIT 1");
        Assert.NotNull(contenido);
        var sobre = JsonDocument.Parse(contenido!).RootElement;
        Assert.Equal(tipo, sobre.GetProperty("tipo").GetString());
        return sobre.GetProperty("datos");
    }

    private static async Task<object?> Escalar(string sql)
    {
        await using var cn = new MySqlConnection(VentasFactory.Conexion);
        await cn.OpenAsync();
        return await new MySqlCommand(sql, cn).ExecuteScalarAsync();
    }

    private static async Task Ejecutar(string sql)
    {
        await using var cn = new MySqlConnection(VentasFactory.Conexion);
        await cn.OpenAsync();
        await new MySqlCommand(sql, cn).ExecuteNonQueryAsync();
    }
}
