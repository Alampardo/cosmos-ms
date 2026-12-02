using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cosmos.Mensajeria;
using Cosmos.Reportes.Models;
using Cosmos.Reportes.Services;
using Cosmos.Reportes.Tests.Infra;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Cosmos.Reportes.Tests;

/// <summary>Modelo de lectura y reportes contra MongoDB real. Cada prueba usa sus propios ids de viaje/venta.</summary>
public class ReportesTests(ReportesFactory app) : IClassFixture<ReportesFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static int _id = 100;
    private static readonly string Hoy = DateTime.Today.ToString("yyyy-MM-dd");

    // =====================================================================
    //  Idempotencia
    // =====================================================================

    [Fact]
    public async Task Un_evento_consumido_dos_veces_no_duplica_datos()
    {
        var viaje = NuevoViaje();
        var emision = Emision(viaje, Canales.Ventanilla, "Terminal Norte", "juan", 120m, 120m);

        var sobre = await app.Publicar(Eventos.BoletosEmitidos, emision);
        await app.Publicar(Eventos.BoletosEmitidos, emision, repetir: sobre);   // el MISMO mensaje (reentrega de RabbitMQ)
        await app.Publicar(Eventos.BoletosEmitidos, emision);                   // otro IdEvento con los mismos boletos (outbox reenviado)

        var boletos = await app.Base.GetCollection<BsonDocument>("boletos").CountDocumentsAsync(new BsonDocument("idVenta", emision.IdVenta));
        Assert.Equal(2, boletos);
        var registrados = await app.Base.GetCollection<BsonDocument>("eventos_procesados").CountDocumentsAsync(new BsonDocument("_id", sobre.IdEvento));
        Assert.Equal(1, registrados);

        // La anulación repetida tampoco descuenta dos veces.
        var anulacion = Anulacion(emision, emision.Boletos[0]);
        var sa = await app.Publicar(Eventos.BoletosAnulados, anulacion);
        await app.Publicar(Eventos.BoletosAnulados, anulacion, repetir: sa);
        await app.Publicar(Eventos.BoletosAnulados, anulacion);
        var r = await Ventas($"sucursal=Terminal Norte");
        var fila = r.GetProperty("filas").EnumerateArray().Single(f => f.GetProperty("vendedor").GetString() == "juan");
        Assert.Equal(1, fila.GetProperty("boletosAnulados").GetInt32());

        // Un boleto ya anulado no "revive" si llega de nuevo su emisión.
        await app.Publicar(Eventos.BoletosEmitidos, emision);
        var estado = await app.Base.GetCollection<BoletoLectura>("boletos").Find(b => b.IdBoleto == emision.Boletos[0].IdBoleto).SingleAsync();
        Assert.Equal(EstadosBoleto.Anulado, estado.Estado);
    }

    // =====================================================================
    //  Los totales coinciden con los boletos emitidos
    // =====================================================================

    [Fact]
    public async Task Los_totales_de_los_tres_reportes_coinciden_con_los_boletos_emitidos()
    {
        var f = new ReportesFactory();
        await using var _ = f;
        // Viaje con 40 asientos y tres ventas: dos en ventanilla (dos sucursales) y una en línea con su pago.
        var viaje = NuevoViaje();
        await f.Publicar(Eventos.ViajeProgramado, new ViajeProgramadoEvento(viaje, 40, DateTime.Now));
        var v1 = Emision(viaje, Canales.Ventanilla, "Terminal Bimodal Santa Cruz", "juan", 120m, 120m);
        var v2 = Emision(viaje, Canales.Ventanilla, "Terminal Cochabamba", "maria", 150m);
        var v3 = Emision(viaje, Canales.EnLinea, null, "pasajero7", 120m);
        foreach (var v in new[] { v1, v2, v3 }) await f.Publicar(Eventos.BoletosEmitidos, v);
        await f.Publicar(Eventos.PagoConfirmado, new PagoConfirmadoEvento(v3.IdReserva, v3.IdPago!.Value, 120m, "BOB", DateTime.Now, "SIMULADA", "SIM-1"));
        await f.Publicar(Eventos.BoletosAnulados, Anulacion(v1, v1.Boletos[1]));

        var emitidos = new[] { v1, v2, v3 }.SelectMany(v => v.Boletos).ToList();
        var montoEmitido = emitidos.Sum(b => b.Precio);                       // 510
        var anulado = v1.Boletos[1].Precio;                                     // 120
        var c = f.Cliente("REPORTES_VER");

        // 1. Ventas por sucursal y vendedor
        var ventas = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/ventas-por-vendedor?desde={Hoy}&hasta={Hoy}", Json);
        var t = ventas.GetProperty("totales");
        Assert.Equal(emitidos.Count, t.GetProperty("boletosEmitidos").GetInt32());
        Assert.Equal(montoEmitido, t.GetProperty("montoEmitido").GetDecimal());
        Assert.Equal(1, t.GetProperty("boletosAnulados").GetInt32());
        Assert.Equal(montoEmitido - anulado, t.GetProperty("montoNeto").GetDecimal());
        Assert.Equal(3, t.GetProperty("ventas").GetInt32());
        var filas = ventas.GetProperty("filas").EnumerateArray().ToList();
        Assert.Equal(montoEmitido, filas.Sum(x => x.GetProperty("montoEmitido").GetDecimal()));   // las filas suman el total
        Assert.Contains(filas, x => x.GetProperty("sucursal").GetString() == "En línea" && x.GetProperty("vendedor").GetString() == "pasajero7");
        var juan = filas.Single(x => x.GetProperty("vendedor").GetString() == "juan");
        Assert.Equal(("Terminal Bimodal Santa Cruz", 2, 240m, 120m),
            (juan.GetProperty("sucursal").GetString(), juan.GetProperty("boletosEmitidos").GetInt32(),
             juan.GetProperty("montoEmitido").GetDecimal(), juan.GetProperty("montoNeto").GetDecimal()));

        // 2. Ocupación por ruta: 3 vigentes de 40 asientos = 7,5 %
        var salida = viaje.FechaHoraSalida.ToString("yyyy-MM-dd");
        var ocup = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/ocupacion-por-ruta?desde={salida}&hasta={salida}", Json);
        var ruta = ocup.GetProperty("filas").EnumerateArray().Single(x => x.GetProperty("idRuta").GetInt32() == viaje.IdRuta);
        Assert.Equal((1, 40, 3, 7.5m, montoEmitido - anulado),
            (ruta.GetProperty("viajes").GetInt32(), ruta.GetProperty("asientosOfrecidos").GetInt32(), ruta.GetProperty("asientosVendidos").GetInt32(),
             ruta.GetProperty("ocupacionPorcentaje").GetDecimal(), ruta.GetProperty("ingresos").GetDecimal()));

        // 3. Ingresos por período
        var ing = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/ingresos?desde={Hoy}&hasta={Hoy}&agrupacion=dia", Json);
        var dia = ing.GetProperty("filas")[0];
        Assert.Equal((emitidos.Count, montoEmitido, 390m, 120m, anulado, montoEmitido - anulado, 120m),
            (dia.GetProperty("boletosEmitidos").GetInt32(), dia.GetProperty("montoEmitido").GetDecimal(), dia.GetProperty("ventanilla").GetDecimal(),
             dia.GetProperty("enLinea").GetDecimal(), dia.GetProperty("montoAnulado").GetDecimal(), dia.GetProperty("montoNeto").GetDecimal(),
             dia.GetProperty("pagosAcreditados").GetDecimal()));
        Assert.Equal(dia.GetProperty("montoNeto").GetDecimal(), ing.GetProperty("totales").GetProperty("montoNeto").GetDecimal());
    }

    [Fact]
    public async Task Una_venta_de_un_viaje_desconocido_igual_aparece_y_su_viaje_queda_sin_capacidad()
    {
        var viaje = NuevoViaje(); // sin viaje.programado (programado antes de existir Reportes)
        await app.Publicar(Eventos.BoletosEmitidos, Emision(viaje, Canales.Ventanilla, "Terminal Oruro", "ana", 80m));
        var salida = viaje.FechaHoraSalida.ToString("yyyy-MM-dd");
        var ocup = await app.Cliente("REPORTES_VER").GetFromJsonAsync<JsonElement>($"/api/reportes/ocupacion-por-ruta?desde={salida}&hasta={salida}", Json);
        Assert.True(ocup.GetProperty("viajesSinCapacidad").GetInt32() >= 1);
        var v = await Ventas("sucursal=Terminal Oruro");
        Assert.Equal(80m, v.GetProperty("totales").GetProperty("montoEmitido").GetDecimal());
    }

    // =====================================================================
    //  Acceso y validaciones
    // =====================================================================

    [Fact]
    public async Task Los_reportes_exigen_REPORTES_VER_y_un_rango_valido()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync($"/api/reportes/ingresos?desde={Hoy}&hasta={Hoy}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Cliente("VENTAS_VER").GetAsync($"/api/reportes/ingresos?desde={Hoy}&hasta={Hoy}")).StatusCode);

        var c = app.Cliente("REPORTES_VER");
        var invertido = await c.GetAsync("/api/reportes/ventas-por-vendedor?desde=2026-12-31&hasta=2026-01-01");
        Assert.Equal(HttpStatusCode.BadRequest, invertido.StatusCode);
        Assert.Contains("no puede ser posterior", await invertido.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/reportes/ocupacion-por-ruta?desde=2025-01-01&hasta=2026-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync("/api/reportes/ocupacion-por-ruta")).StatusCode); // sin rango
        Assert.Equal(HttpStatusCode.BadRequest, (await c.GetAsync($"/api/reportes/ingresos?desde={Hoy}&hasta={Hoy}&agrupacion=anio")).StatusCode);
    }

    [Fact]
    public void Los_periodos_cubren_el_rango_por_dia_semana_y_mes()
    {
        var d = new DateOnly(2026, 11, 20); var h = new DateOnly(2026, 12, 3); // viernes 20/11 a jueves 3/12
        Assert.Equal(14, ReporteService.Periodos(d, h, "dia").Count());
        var semanas = ReporteService.Periodos(d, h, "semana").ToList();
        Assert.Equal([(d, new DateOnly(2026, 11, 22)), (new DateOnly(2026, 11, 23), new DateOnly(2026, 11, 29)), (new DateOnly(2026, 11, 30), h)],
            semanas.Select(s => (s.Inicio, s.Fin)).ToList());
        var meses = ReporteService.Periodos(d, h, "mes").ToList();
        Assert.Equal(["Noviembre 2026", "Diciembre 2026"], meses.Select(m => m.Nombre).ToList());
    }

    // =====================================================================
    //  Reprogramación (HU32) y reporte de anulados y reprogramados (HU44)
    // =====================================================================

    [Fact]
    public async Task Un_boleto_reprogramado_se_cuenta_una_vez_y_aparece_con_la_anulacion_en_su_reporte()
    {
        var f = new ReportesFactory();
        await using var _ = f;
        var viajeA = NuevoViaje();
        var viajeB = viajeA with { IdViaje = Interlocked.Increment(ref _id), FechaHoraSalida = viajeA.FechaHoraSalida.AddDays(1) };
        await f.Publicar(Eventos.ViajeProgramado, new ViajeProgramadoEvento(viajeA, 40, DateTime.Now));
        await f.Publicar(Eventos.ViajeProgramado, new ViajeProgramadoEvento(viajeB, 40, DateTime.Now));
        var venta = Emision(viajeA, Canales.Ventanilla, "Terminal Sur", "luis", 120m, 120m);
        await f.Publicar(Eventos.BoletosEmitidos, venta);

        var b0 = venta.Boletos[0];
        var reprogramacion = new BoletoReprogramadoEvento(venta.IdVenta, b0.IdBoleto, b0.Codigo, b0.IdBoleto + 50, "CSM-NUEVO" + venta.IdVenta,
            9, viajeB, "supervisor", "Cambio de fecha", DateTime.Now);
        await f.Publicar(Eventos.BoletoReprogramado, reprogramacion);
        await f.Publicar(Eventos.BoletoReprogramado, reprogramacion);   // reenviado con otro IdEvento: no duplica
        await f.Publicar(Eventos.BoletosAnulados, Anulacion(venta, venta.Boletos[1]));
        var c = f.Cliente("REPORTES_VER");

        // La venta sigue siendo de 2 boletos (el reprogramado lo reemplaza el nuevo, con su fecha de venta y precio).
        var ventas = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/ventas-por-vendedor?desde={Hoy}&hasta={Hoy}&sucursal=Terminal Sur", Json);
        var fila = ventas.GetProperty("filas")[0];
        Assert.Equal(2, fila.GetProperty("boletosEmitidos").GetInt32());
        Assert.Equal(240m, fila.GetProperty("montoEmitido").GetDecimal());
        Assert.Equal(1, fila.GetProperty("boletosAnulados").GetInt32());
        Assert.Equal(120m, fila.GetProperty("montoNeto").GetDecimal());

        // La ocupación pasa al viaje nuevo: de los dos viajes de la ruta, un solo asiento vendido.
        var desde = viajeA.FechaHoraSalida.ToString("yyyy-MM-dd");
        var hasta = viajeB.FechaHoraSalida.ToString("yyyy-MM-dd");
        var ocupacion = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/ocupacion-por-ruta?desde={desde}&hasta={hasta}", Json);
        var ruta = ocupacion.GetProperty("filas").EnumerateArray().Single(x => x.GetProperty("idRuta").GetInt32() == viajeA.IdRuta);
        Assert.Equal(2, ruta.GetProperty("viajes").GetInt32());
        Assert.Equal(1, ruta.GetProperty("asientosVendidos").GetInt32());

        // HU44: el anulado y el reprogramado, con su motivo y su responsable.
        var reporte = await c.GetFromJsonAsync<JsonElement>($"/api/reportes/anulados-reprogramados?desde={Hoy}&hasta={Hoy}", Json);
        Assert.Equal(1, reporte.GetProperty("anulados").GetInt32());
        Assert.Equal(120m, reporte.GetProperty("montoAnulado").GetDecimal());
        Assert.Equal(1, reporte.GetProperty("reprogramados").GetInt32());
        var filas = reporte.GetProperty("filas").EnumerateArray().ToList();
        var rep = filas.Single(x => x.GetProperty("tipo").GetString() == "REPROGRAMADO");
        Assert.Equal(b0.Codigo, rep.GetProperty("codigo").GetString());
        Assert.Equal("supervisor", rep.GetProperty("responsable").GetString());
        Assert.Equal("Cambio de fecha", rep.GetProperty("motivo").GetString());
        Assert.Contains(reprogramacion.CodigoNuevo, rep.GetProperty("reprogramadoA").GetString());
        var anu = filas.Single(x => x.GetProperty("tipo").GetString() == "ANULADO");
        Assert.Equal("admin", anu.GetProperty("responsable").GetString());

        // El reporte exige REPORTES_VER.
        Assert.Equal(HttpStatusCode.Forbidden, (await f.Cliente("VENTAS_VER").GetAsync($"/api/reportes/anulados-reprogramados?desde={Hoy}&hasta={Hoy}")).StatusCode);
    }

    // =====================================================================
    //  Ayudas
    // =====================================================================

    private static ViajeInfo NuevoViaje()
    {
        var id = Interlocked.Increment(ref _id);
        return new ViajeInfo(id, 900 + id, "Santa Cruz de la Sierra", $"Destino {id}", DateTime.Today.AddDays(2).AddHours(8), "CAMA", "101");
    }

    private static BoletosEmitidosEvento Emision(ViajeInfo viaje, string canal, string? sucursal, string vendedor, params decimal[] precios)
    {
        var idVenta = Interlocked.Increment(ref _id);
        var boletos = precios.Select((p, i) => new BoletoEmitidoInfo(idVenta * 100 + i, $"CSM-T{idVenta}{i}", (short)(i + 1), p)).ToList();
        return new BoletosEmitidosEvento(idVenta, idVenta, DateTime.Now, canal, canal == Canales.EnLinea ? idVenta : null,
            idVenta, vendedor, sucursal, $"CLI-{idVenta}", "Cliente Prueba", viaje, boletos, boletos.Sum(b => b.Precio));
    }

    private static BoletosAnuladosEvento Anulacion(BoletosEmitidosEvento v, BoletoEmitidoInfo b) =>
        new(v.IdVenta, v.IdReserva, v.IdPago, [new BoletoAnuladoInfo(b.IdBoleto, b.Codigo, b.NumeroAsiento, b.Precio)], b.Precio, "admin", "Prueba", DateTime.Now);

    private Task<JsonElement> Ventas(string filtro) =>
        app.Cliente("REPORTES_VER").GetFromJsonAsync<JsonElement>($"/api/reportes/ventas-por-vendedor?desde={Hoy}&hasta={Hoy}&{filtro}", Json);
}
