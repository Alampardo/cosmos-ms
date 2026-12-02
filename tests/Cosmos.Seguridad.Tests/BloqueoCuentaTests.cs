using System.Net;
using System.Net.Http.Json;
using Cosmos.Seguridad.Tests.Infra;

namespace Cosmos.Seguridad.Tests;

/// <summary>HU08: la cuenta se bloquea tras 3 intentos fallidos seguidos y un administrador puede desbloquearla.</summary>
[Collection(SeguridadCollection.Nombre)]
public class BloqueoCuentaTests(SeguridadFactory app)
{
    private static Task<HttpResponseMessage> Login(HttpClient c, string usuario, string password) =>
        c.PostAsJsonAsync("/api/auth/login", new { usuario, password });

    private static async Task<string> Detalle(HttpResponseMessage r) =>
        (await r.Content.ReadFromJsonAsync<Problema>())!.Detail;

    [Fact]
    public async Task Tres_intentos_fallidos_seguidos_bloquean_la_cuenta_aunque_despues_la_clave_sea_correcta()
    {
        var admin = await app.AdminAsync();
        var (_, username, password) = await app.NuevoUsuarioAsync(admin);
        var c = app.Anonimo();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(c, username, "mala-1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(c, username, "mala-2")).StatusCode);

        var tercero = await Login(c, username, "mala-3");
        Assert.Equal(HttpStatusCode.Locked, tercero.StatusCode);
        Assert.Contains("bloqueada por 15 minutos", await Detalle(tercero));

        var conClaveCorrecta = await Login(c, username, password);
        Assert.Equal(HttpStatusCode.Locked, conClaveCorrecta.StatusCode);
        Assert.Contains("bloqueada por intentos fallidos hasta las", await Detalle(conClaveCorrecta));
    }

    [Fact]
    public async Task El_administrador_ve_el_bloqueo_y_puede_desbloquear_la_cuenta()
    {
        var admin = await app.AdminAsync();
        var (id, username, password) = await app.NuevoUsuarioAsync(admin);
        var c = app.Anonimo();
        for (var i = 0; i < 3; i++) await Login(c, username, "mala");

        var bloqueado = await admin.GetFromJsonAsync<SeguridadFactory.Usuario>($"/api/usuarios/{id}");
        Assert.NotNull(bloqueado!.BloqueadoHasta);

        var r = await admin.PostAsync($"/api/usuarios/{id}/desbloquear", null);
        r.EnsureSuccessStatusCode();
        Assert.Null((await r.Content.ReadFromJsonAsync<SeguridadFactory.Usuario>())!.BloqueadoHasta);

        Assert.Equal(HttpStatusCode.OK, (await Login(c, username, password)).StatusCode);
    }

    [Fact]
    public async Task Desbloquear_exige_SEGURIDAD_GESTIONAR()
    {
        var admin = await app.AdminAsync();
        var (id, _, _) = await app.NuevoUsuarioAsync(admin);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonimo().PostAsync($"/api/usuarios/{id}/desbloquear", null)).StatusCode);
    }

    [Fact]
    public async Task Un_inicio_de_sesion_correcto_reinicia_el_contador()
    {
        var admin = await app.AdminAsync();
        var (_, username, password) = await app.NuevoUsuarioAsync(admin);
        var c = app.Anonimo();

        await Login(c, username, "mala");
        await Login(c, username, "mala");
        Assert.Equal(HttpStatusCode.OK, (await Login(c, username, password)).StatusCode);

        // Dos fallos más: con el contador reiniciado todavía no se bloquea.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(c, username, "mala")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Login(c, username, "mala")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Login(c, username, password)).StatusCode);
    }

    [Fact]
    public async Task El_bloqueo_vencido_permite_iniciar_sesion()
    {
        var admin = await app.AdminAsync();
        var (id, username, password) = await app.NuevoUsuarioAsync(admin);
        var c = app.Anonimo();
        for (var i = 0; i < 3; i++) await Login(c, username, "mala");

        await app.FijarBloqueoAsync(id, DateTime.Now.AddMinutes(-1)); // pasaron los 15 minutos
        Assert.Equal(HttpStatusCode.OK, (await Login(c, username, password)).StatusCode);
    }

    [Fact]
    public async Task Un_usuario_inexistente_recibe_el_mismo_mensaje_que_una_clave_incorrecta()
    {
        var r = await Login(app.Anonimo(), "no-existe-nadie", "loquesea");
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        Assert.Equal("Usuario o contraseña incorrectos.", await Detalle(r));
    }

    private record Problema(string Detail);
}
