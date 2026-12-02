using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Ventas.Tests.Infra;

namespace Cosmos.Ventas.Tests;

/// <summary>Gestión de clientes: alta, búsqueda, corrección, ficha con compras, baja protegida y permisos.</summary>
[Collection(VentasCollection.Nombre)]
public class ClientesTests(VentasFactory app)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static int _bus = 4000; // ver los rangos en ReprogramacionTests

    /// <summary>Documento único por ejecución: la base de pruebas se comparte entre clases.</summary>
    private static string Doc(string prefijo) => $"{prefijo}-{Guid.NewGuid().ToString("N")[..8]}".ToUpperInvariant();

    [Fact]
    public async Task Registrar_buscar_y_corregir_un_cliente()
    {
        var admin = app.Admin();
        var doc = Doc("GC");
        var apellido = "Quispe" + doc[^4..];

        var alta = await admin.PostAsJsonAsync("/api/clientes",
            new { documento = doc.ToLowerInvariant(), nombres = " Rosa ", apellidos = apellido, telefono = "70000001", email = "Rosa@Correo.BO" });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var c = await alta.Content.ReadFromJsonAsync<JsonElement>(Json);
        var id = c.GetProperty("idCliente").GetInt32();
        Assert.Equal(doc, c.GetProperty("documento").GetString());           // en mayúsculas
        Assert.Equal("Rosa", c.GetProperty("nombres").GetString());          // sin espacios
        Assert.Equal("rosa@correo.bo", c.GetProperty("email").GetString());
        Assert.Equal(0, c.GetProperty("compras").GetInt32());
        Assert.True(c.GetProperty("puedeEliminar").GetBoolean());

        // Búsqueda por texto (apellido) y por documento exacto.
        var porTexto = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes?q={apellido}", Json);
        Assert.Equal(1, porTexto.GetProperty("total").GetInt32());
        var porDoc = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes?documento={doc}", Json);
        Assert.Equal(id, porDoc.GetProperty("items")[0].GetProperty("idCliente").GetInt32());

        // El documento no se repite, ni al crear ni al editar.
        var repetido = await admin.PostAsJsonAsync("/api/clientes", new { documento = doc, nombres = "Otra", apellidos = "Persona" });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);
        var otroDoc = Doc("GC");
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/clientes", new { documento = otroDoc, nombres = "Otro", apellidos = "Cliente" })).StatusCode);
        var choque = await admin.PutAsJsonAsync($"/api/clientes/{id}", new { documento = otroDoc, nombres = "Rosa", apellidos = apellido });
        Assert.Equal(HttpStatusCode.Conflict, choque.StatusCode);

        // Corrección de los datos de contacto (sin teléfono: queda vacío).
        var edicion = await admin.PutAsJsonAsync($"/api/clientes/{id}", new { documento = doc, nombres = "Rosa María", apellidos = apellido, email = "rosa.maria@correo.bo" });
        Assert.Equal(HttpStatusCode.OK, edicion.StatusCode);
        var editado = await edicion.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Rosa María", editado.GetProperty("nombres").GetString());
        Assert.Equal(JsonValueKind.Null, editado.GetProperty("telefono").ValueKind);

        // Validaciones del DTO y cliente inexistente.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/clientes", new { documento = "a b", nombres = "X", apellidos = "Y" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/clientes/999999")).StatusCode);
    }

    [Fact]
    public async Task La_ficha_resume_las_compras_y_un_cliente_que_compro_no_se_elimina()
    {
        var admin = app.Admin();
        var doc = Doc("GV");
        var idViaje = await ProgramarViaje();

        // La venta en ventanilla registra al cliente por su documento.
        var reserva = await admin.PostAsJsonAsync("/api/reservas", new
        {
            idViaje,
            cliente = new { documento = doc, nombres = "Juan", apellidos = "Mamani" },
            asientos = new[] { new { numero = 1, pasajero = new { documento = doc, nombres = "Juan", apellidos = "Mamani" } } }
        });
        Assert.Equal(HttpStatusCode.Created, reserva.StatusCode);
        var idReserva = (await reserva.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idReserva").GetInt32();
        var venta = await (await admin.PostAsync($"/api/reservas/{idReserva}/confirmar", null)).Content.ReadFromJsonAsync<JsonElement>(Json);

        var ficha = (await admin.GetFromJsonAsync<JsonElement>($"/api/clientes?documento={doc}", Json)).GetProperty("items")[0];
        var id = ficha.GetProperty("idCliente").GetInt32();
        Assert.Equal(1, ficha.GetProperty("compras").GetInt32());
        Assert.Equal(venta.GetProperty("total").GetDecimal(), ficha.GetProperty("totalComprado").GetDecimal());
        Assert.NotEqual(JsonValueKind.Null, ficha.GetProperty("ultimaCompra").ValueKind);
        Assert.False(ficha.GetProperty("puedeEliminar").GetBoolean());

        // Sus compras, para la ficha.
        var compras = await admin.GetFromJsonAsync<JsonElement>($"/api/ventas?idCliente={id}", Json);
        Assert.Equal(1, compras.GetProperty("total").GetInt32());
        Assert.Equal(venta.GetProperty("idVenta").GetInt32(), compras.GetProperty("items")[0].GetProperty("idVenta").GetInt32());

        // Con compras no se elimina; sin compras, sí.
        var baja = await admin.DeleteAsync($"/api/clientes/{id}");
        Assert.Equal(HttpStatusCode.Conflict, baja.StatusCode);
        Assert.Contains("compras", await baja.Content.ReadAsStringAsync());

        var sinCompras = await (await admin.PostAsJsonAsync("/api/clientes", new { documento = Doc("GV"), nombres = "Ana", apellidos = "Flores" }))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        var idSin = sinCompras.GetProperty("idCliente").GetInt32();
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/clientes/{idSin}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/clientes/{idSin}")).StatusCode);
    }

    [Fact]
    public async Task La_edad_se_calcula_desde_la_fecha_de_nacimiento()
    {
        var admin = app.Admin();
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        // Cumple 30 mañana: hoy todavía tiene 29.
        var nacimiento = hoy.AddYears(-30).AddDays(1);

        var alta = await admin.PostAsJsonAsync("/api/clientes",
            new { documento = Doc("GE"), nombres = "Luis", apellidos = "Vargas", fechaNacimiento = nacimiento.ToString("yyyy-MM-dd") });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var c = await alta.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(nacimiento.ToString("yyyy-MM-dd"), c.GetProperty("fechaNacimiento").GetString());
        Assert.Equal(29, c.GetProperty("edad").GetInt32());

        // Sin fecha, sin edad. Fecha futura o de más de 120 años → 400.
        var sinFecha = await (await admin.PostAsJsonAsync("/api/clientes", new { documento = Doc("GE"), nombres = "Eva", apellidos = "Rojas" }))
            .Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(JsonValueKind.Null, sinFecha.GetProperty("edad").ValueKind);
        var futura = await admin.PostAsJsonAsync("/api/clientes",
            new { documento = Doc("GE"), nombres = "X", apellidos = "Y", fechaNacimiento = hoy.AddDays(1).ToString("yyyy-MM-dd") });
        Assert.Equal(HttpStatusCode.BadRequest, futura.StatusCode);
        var antigua = await admin.PostAsJsonAsync("/api/clientes",
            new { documento = Doc("GE"), nombres = "X", apellidos = "Y", fechaNacimiento = hoy.AddYears(-121).ToString("yyyy-MM-dd") });
        Assert.Equal(HttpStatusCode.BadRequest, antigua.StatusCode);

        // Reservar con el mismo documento no borra la fecha registrada (el comprador de una reserva no la trae).
        var doc = c.GetProperty("documento").GetString()!;
        var reserva = await admin.PostAsJsonAsync("/api/reservas", new
        {
            idViaje = await ProgramarViaje(),
            cliente = new { documento = doc, nombres = "Luis", apellidos = "Vargas" },
            asientos = new[] { new { numero = 1, pasajero = new { documento = doc, nombres = "Luis", apellidos = "Vargas" } } }
        });
        Assert.Equal(HttpStatusCode.Created, reserva.StatusCode);
        var despues = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes/{c.GetProperty("idCliente").GetInt32()}", Json);
        Assert.Equal(29, despues.GetProperty("edad").GetInt32());
    }

    [Fact]
    public async Task Un_invitado_que_reserva_con_un_CI_ajeno_no_cambia_los_datos_del_cliente()
    {
        var admin = app.Admin();
        var doc = Doc("GI");
        var alta = await (await admin.PostAsJsonAsync("/api/clientes",
            new { documento = doc, nombres = "Carmen", apellidos = "Rojas", email = "carmen@correo.bo" })).Content.ReadFromJsonAsync<JsonElement>(Json);
        var id = alta.GetProperty("idCliente").GetInt32();
        var sinCorreo = await (await admin.PostAsJsonAsync("/api/clientes",
            new { documento = Doc("GI"), nombres = "Pedro", apellidos = "Choque" })).Content.ReadFromJsonAsync<JsonElement>(Json);

        // Un invitado reserva con el CI de Carmen, otro nombre y su propio correo.
        var invitado = app.Invitado(-4700);
        object Reserva(int idViaje, string documento) => new
        {
            idViaje,
            cliente = new { documento, nombres = "Otra", apellidos = "Persona", email = "intruso@correo.bo" },
            asientos = new[] { new { numero = 1, pasajero = new { documento = $"P-{documento}", nombres = "P", apellidos = "Q" } } }
        };
        var r = await invitado.PostAsJsonAsync("/api/reservas", Reserva(await ProgramarViaje(), doc));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var carmen = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes/{id}", Json);
        Assert.Equal("Carmen", carmen.GetProperty("nombres").GetString());
        Assert.Equal("carmen@correo.bo", carmen.GetProperty("email").GetString());

        // A un cliente sin correo, el invitado solo le completa el correo; el nombre no cambia.
        Assert.Equal(HttpStatusCode.NoContent, (await invitado.DeleteAsync($"/api/reservas/{(await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idReserva").GetInt32()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await invitado.PostAsJsonAsync("/api/reservas", Reserva(await ProgramarViaje(), sinCorreo.GetProperty("documento").GetString()!))).StatusCode);
        var pedro = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes/{sinCorreo.GetProperty("idCliente").GetInt32()}", Json);
        Assert.Equal("Pedro", pedro.GetProperty("nombres").GetString());
        Assert.Equal("intruso@correo.bo", pedro.GetProperty("email").GetString());

        // El vendedor (CLIENTES_GESTIONAR) sí actualiza los datos al reservar en ventanilla.
        var v = await app.Vendedor(4701).PostAsJsonAsync("/api/reservas", new
        {
            idViaje = await ProgramarViaje(),
            cliente = new { documento = doc, nombres = "Carmen Rosa", apellidos = "Rojas", email = "carmen.rosa@correo.bo" },
            asientos = new[] { new { numero = 1, pasajero = new { documento = $"V-{doc}", nombres = "P", apellidos = "Q" } } }
        });
        Assert.Equal(HttpStatusCode.Created, v.StatusCode);
        carmen = await admin.GetFromJsonAsync<JsonElement>($"/api/clientes/{id}", Json);
        Assert.Equal("Carmen Rosa", carmen.GetProperty("nombres").GetString());
        Assert.Equal("carmen.rosa@correo.bo", carmen.GetProperty("email").GetString());
    }

    [Fact]
    public async Task Solo_con_CLIENTES_GESTIONAR_se_ven_y_se_editan_los_clientes()
    {
        Assert.Equal(HttpStatusCode.OK, (await app.Vendedor(4501).GetAsync("/api/clientes")).StatusCode);
        // Un pasajero no ve los datos de otros compradores.
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Pasajero(4502).GetAsync("/api/clientes")).StatusCode);
        // Decide el permiso, no el rol: un VENDEDOR sin CLIENTES_GESTIONAR tampoco entra.
        var sinPermiso = app.Cliente(4503, "vendedor4503", ["VENDEDOR"], ["VENTAS_CREAR", "VENTAS_VER", "VENTAS_EFECTIVO"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await sinPermiso.GetAsync("/api/clientes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await sinPermiso.PostAsJsonAsync("/api/clientes", new { documento = Doc("GP"), nombres = "X", apellidos = "Y" })).StatusCode);
    }

    [Fact]
    public async Task Ocho_altas_simultaneas_del_mismo_documento_dejan_un_solo_cliente()
    {
        var doc = Doc("GS");
        var codigos = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
            (await app.Vendedor(4600 + i).PostAsJsonAsync("/api/clientes", new { documento = doc, nombres = $"Cliente {i}", apellidos = "Simultáneo" })).StatusCode));

        Assert.Equal(1, codigos.Count(c => c == HttpStatusCode.Created));
        Assert.All(codigos, c => Assert.True(c is HttpStatusCode.Created or HttpStatusCode.Conflict, $"Código inesperado {c}"));
        var lista = await app.Admin().GetFromJsonAsync<JsonElement>($"/api/clientes?documento={doc}", Json);
        Assert.Equal(1, lista.GetProperty("total").GetInt32());
    }

    private async Task<int> ProgramarViaje()
    {
        var r = await app.Admin().PostAsJsonAsync("/api/viajes",
            new { idHorario = 1, idBus = Interlocked.Increment(ref _bus), fechaSalida = app.NuevaFecha() });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("idViaje").GetInt32();
    }
}
