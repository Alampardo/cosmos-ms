using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Cosmos.Mensajeria;
using Cosmos.Notificaciones.Services.Interfaces;
using Cosmos.Notificaciones.Tests.Infra;
using Microsoft.Extensions.DependencyInjection;

namespace Cosmos.Notificaciones.Tests;

[Collection(NotificacionesCollection.Nombre)]
public class NotificacionesTests(NotificacionesFactory app)
{
    private static readonly ViajeInfo Viaje = new(7, 1, "Santa Cruz de la Sierra", "Cochabamba",
        new DateTime(2026, 12, 3, 8, 0, 0), "SEMICAMA", "205");

    // =====================================================================
    //  Idempotencia
    // =====================================================================

    [Fact]
    public async Task Un_evento_repetido_no_duplica_el_correo()
    {
        var para = Correo();
        var sobre = Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-AAAA000001"));

        // El mismo evento 3 veces seguidas y 5 a la vez (reentregas de RabbitMQ, dos consumidores...).
        for (var i = 0; i < 3; i++) await Manejar(sobre);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Manejar(sobre)));
        await Procesar(DateTime.Now);
        await Procesar(DateTime.Now.AddMinutes(10));

        Assert.Equal(1, app.Correo.EntregadosA(para, "CSM-AAAA000001"));
        var historial = await Historial(para);
        Assert.Single(historial);
        Assert.Equal("ENVIADO", historial[0].GetProperty("estado").GetString());
        Assert.Equal(sobre.IdEvento, historial[0].GetProperty("idEvento").GetString());
        Assert.Equal(1, historial[0].GetProperty("intentos").GetInt32());
    }

    [Fact]
    public async Task Dos_eventos_distintos_con_los_mismos_datos_son_dos_correos()
    {
        // La idempotencia es por IdEvento, no por contenido: dos ventas iguales son dos avisos.
        var para = Correo();
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-BBBB000001")));
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-BBBB000001")));
        await Procesar(DateTime.Now);
        Assert.Equal(2, app.Correo.EntregadosA(para, "CSM-BBBB000001"));
    }

    // =====================================================================
    //  Reintentos
    // =====================================================================

    [Fact]
    public async Task Si_el_servidor_de_correo_no_responde_se_reintenta_con_espera_creciente_sin_perder_el_correo()
    {
        var para = Correo();
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-CCCC000001")));
        app.Correo.FallarProximos(3);
        var t0 = DateTime.Now;

        // Intento 1 (falla): queda PENDIENTE y el próximo va 5 s después (base).
        await Procesar(t0);
        var n = (await Historial(para)).Single();
        Assert.Equal("PENDIENTE", n.GetProperty("estado").GetString());
        Assert.Equal(1, n.GetProperty("intentos").GetInt32());
        Assert.Contains("SocketException", n.GetProperty("ultimoError").GetString());
        AssertCerca(t0.AddSeconds(5), n.GetProperty("proximoIntento").GetDateTime());

        // Antes de que venza la espera no se intenta de nuevo.
        var llamadas = app.Correo.Llamadas;
        await Procesar(t0.AddSeconds(3));
        Assert.Equal(llamadas, app.Correo.Llamadas);

        // Intento 2 (falla): espera 10 s. Intento 3 (falla): espera 20 s. La espera se duplica.
        var t1 = t0.AddSeconds(5);
        await Procesar(t1);
        n = (await Historial(para)).Single();
        Assert.Equal(2, n.GetProperty("intentos").GetInt32());
        AssertCerca(t1.AddSeconds(10), n.GetProperty("proximoIntento").GetDateTime());

        var t2 = t1.AddSeconds(10);
        await Procesar(t2);
        n = (await Historial(para)).Single();
        Assert.Equal(3, n.GetProperty("intentos").GetInt32());
        AssertCerca(t2.AddSeconds(20), n.GetProperty("proximoIntento").GetDateTime());
        Assert.Equal(0, app.Correo.EntregadosA(para, "CSM-CCCC000001"));

        // El servidor vuelve: el intento 4 entrega el correo, una sola vez.
        await Procesar(t2.AddSeconds(20));
        n = (await Historial(para)).Single();
        Assert.Equal("ENVIADO", n.GetProperty("estado").GetString());
        Assert.Equal(4, n.GetProperty("intentos").GetInt32());
        Assert.Equal(JsonValueKind.Null, n.GetProperty("ultimoError").ValueKind);
        Assert.Equal(1, app.Correo.EntregadosA(para, "CSM-CCCC000001"));
    }

    [Fact]
    public async Task La_espera_entre_reintentos_tiene_tope_y_nunca_se_deja_de_reintentar()
    {
        var para = Correo();
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-DDDD000001")));
        app.Correo.FallarProximos(8);
        var t = DateTime.Now;
        var esperas = new List<double>();
        for (var i = 0; i < 8; i++)
        {
            await Procesar(t);
            var proximo = (await Historial(para)).Single().GetProperty("proximoIntento").GetDateTime();
            esperas.Add(Math.Round((proximo - t).TotalSeconds));
            t = proximo;
        }
        // base 5 s, tope 60 s (configuración de la prueba): 5, 10, 20, 40, 60, 60...
        Assert.Equal([5, 10, 20, 40, 60, 60, 60, 60], esperas);
        await Procesar(t);
        Assert.Equal(1, app.Correo.EntregadosA(para, "CSM-DDDD000001"));
    }

    // =====================================================================
    //  Los tres eventos
    // =====================================================================

    [Fact]
    public async Task Cada_evento_genera_su_correo_con_los_datos_correspondientes()
    {
        var para = Correo();
        await Manejar(Sobre.Crear(Eventos.PagoConfirmado, "cosmos.pagos",
            new PagoConfirmadoEvento(501, 77, 160m, "BOB", DateTime.Now, "SIMULADA", "SIM-XYZ", para, "Ana Rojas")));
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-EEEE000001", idReserva: 501)));
        await Manejar(Sobre.Crear(Eventos.BoletosAnulados, "cosmos.ventas",
            new BoletosAnuladosEvento(90, 501, 77, [new BoletoAnuladoInfo(1, "CSM-EEEE000001", 4, 80m)], 80m, "admin",
                "Cambio de fecha", DateTime.Now, para, "Ana Rojas", Viaje)));
        await Procesar(DateTime.Now);

        var correos = app.Correo.Entregados.Where(c => c.Para == para).ToList();
        Assert.Equal(3, correos.Count);
        var pago = Assert.Single(correos, c => c.Asunto.StartsWith("Pago recibido"));
        Assert.Contains("Bs 160,00", pago.Asunto);
        Assert.Contains("SIM-XYZ", pago.Texto);
        var emision = Assert.Single(correos, c => c.Asunto.Contains("Santa Cruz de la Sierra → Cochabamba"));
        Assert.Contains("CSM-EEEE000001", emision.Html);
        Assert.Contains("jueves 3 de diciembre de 2026, 08:00", emision.Texto);
        var anulacion = Assert.Single(correos, c => c.Asunto.Contains("anulado"));
        Assert.Contains("Cambio de fecha", anulacion.Texto);
        Assert.Contains("Le devolveremos Bs 80,00", anulacion.Texto);
        Assert.All(correos, c => Assert.EndsWith("@correotecnoweb.com", c.MessageId));

        var historial = await Historial(para);
        Assert.Equal(3, historial.Count);
        Assert.All(historial, h => Assert.Equal(501, h.GetProperty("idReserva").GetInt32()));
    }

    [Fact]
    public async Task Sin_correo_del_comprador_queda_registrado_como_omitido_y_no_se_envia()
    {
        var llamadas = app.Correo.Llamadas;
        var sobre = Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(null, "CSM-FFFF000001", idReserva: 777001));
        await Manejar(sobre);
        await Procesar(DateTime.Now);
        Assert.Equal(llamadas, app.Correo.Llamadas);

        var r = await app.Cliente("NOTIFICACIONES_VER").GetFromJsonAsync<JsonElement>("/api/notificaciones?idReserva=777001");
        var n = Assert.Single(r.GetProperty("items").EnumerateArray());
        Assert.Equal("OMITIDO", n.GetProperty("estado").GetString());
    }

    // =====================================================================
    //  Historial
    // =====================================================================

    [Fact]
    public async Task El_historial_exige_NOTIFICACIONES_VER_y_devuelve_el_correo_completo()
    {
        var para = Correo();
        await Manejar(Sobre.Crear(Eventos.BoletosEmitidos, "cosmos.ventas", Emision(para, "CSM-GGGG000001")));
        await Procesar(DateTime.Now);

        Assert.Equal(HttpStatusCode.Unauthorized, (await app.CreateClient().GetAsync("/api/notificaciones")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Cliente("VENTAS_VER").GetAsync("/api/notificaciones")).StatusCode);

        var id = (await Historial(para)).Single().GetProperty("idNotificacion").GetInt32();
        var detalle = await app.Cliente("NOTIFICACIONES_VER").GetFromJsonAsync<JsonElement>($"/api/notificaciones/{id}");
        Assert.Contains("CSM-GGGG000001", detalle.GetProperty("cuerpoHtml").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await app.Cliente("NOTIFICACIONES_VER").GetAsync("/api/notificaciones/999999")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await app.Cliente("NOTIFICACIONES_VER").GetAsync("/api/notificaciones?desde=2026-12-10&hasta=2026-12-01")).StatusCode);
    }

    // ------------------------------------------------------------------ ayudas

    private static string Correo() => $"p{Guid.NewGuid():N}"[..12] + "@correotecnoweb.com";

    private static BoletosEmitidosEvento Emision(string? para, string codigo, int idReserva = 100) => new(
        IdVenta: 40, IdReserva: idReserva, FechaVenta: DateTime.Now, Canal: Canales.Ventanilla, IdPago: null,
        IdUsuarioVendedor: 2, UsernameVendedor: "victor", Sucursal: "Terminal Santa Cruz",
        ClienteDocumento: "7788990", ClienteNombre: "Ana Rojas", Viaje: Viaje,
        Boletos: [new BoletoEmitidoInfo(1, codigo, 4, 80m)], Total: 80m, ClienteEmail: para);

    /// <summary>Como lo haría el consumidor de RabbitMQ: un scope por mensaje.</summary>
    private async Task Manejar(Sobre sobre)
    {
        using var scope = app.Services.CreateScope();
        var manejador = scope.ServiceProvider.GetServices<IManejadorEvento>().Single(m => m.Tipo == sobre.Tipo);
        await manejador.ManejarAsync(sobre, CancellationToken.None);
    }

    private async Task Procesar(DateTime ahora)
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IEnvioCorreos>().ProcesarPendientesAsync(ahora);
    }

    private async Task<List<JsonElement>> Historial(string para)
    {
        var r = await app.Cliente("NOTIFICACIONES_VER").GetFromJsonAsync<JsonElement>($"/api/notificaciones?destinatario={para}&tamano=50");
        return r.GetProperty("items").EnumerateArray().ToList();
    }

    /// <summary>DATETIME de MariaDB no guarda fracciones de segundo: se compara con un segundo de margen.</summary>
    private static void AssertCerca(DateTime esperado, DateTime real) =>
        Assert.True(Math.Abs((real - esperado).TotalSeconds) <= 1, $"Se esperaba ~{esperado:HH:mm:ss.fff} y fue {real:HH:mm:ss.fff}");
}
