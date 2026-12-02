using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using MySqlConnector;

namespace Cosmos.Seguridad.Tests.Infra;

/// <summary>
/// Levanta Cosmos.Seguridad en memoria contra MySQL/MariaDB REAL, en la base db_cosmos_seguridad_test creada con
/// el mismo db/db_cosmos_seguridad.sql (roles y permisos iniciales). El administrador lo siembra el propio
/// servicio al arrancar (admin / Admin123*).
/// </summary>
public class SeguridadFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BaseDatos = "db_cosmos_seguridad_test";
    public const string ClaveAdmin = "Admin123*";

    /// <summary>Servidor de pruebas (usuario con permiso para crear bases). Por defecto, XAMPP;
    /// con Docker: COSMOS_TEST_MYSQL="Server=127.0.0.1;Port=3307;User=root;Password=...;"</summary>
    public static readonly string Servidor = Environment.GetEnvironmentVariable("COSMOS_TEST_MYSQL") is { Length: > 0 } s
        ? (s.EndsWith(';') ? s : s + ";") : "Server=localhost;Port=3306;User=root;Password=;";
    public static string Conexion => $"{Servidor}Database={BaseDatos};";

    private int _secuencia;

    public async Task InitializeAsync()
    {
        var script = await File.ReadAllTextAsync(RutaScript());
        await using var cn = new MySqlConnection(Servidor);
        await cn.OpenAsync();
        await using var cmd = new MySqlCommand(script.Replace("db_cosmos_seguridad", BaseDatos), cn);
        await cmd.ExecuteNonQueryAsync();
    }

    public new Task DisposeAsync() => base.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting (y no ConfigureAppConfiguration): Program.cs lee la cadena antes de Build().
        builder.UseSetting("ConnectionStrings:Seguridad", Conexion);
        builder.UseSetting("SeedAdmin:Password", ClaveAdmin);
    }

    /// <summary>Cliente sin token (para iniciar sesión).</summary>
    public HttpClient Anonimo() => CreateClient();

    public async Task<HttpClient> AdminAsync()
    {
        var c = CreateClient();
        var r = await c.PostAsJsonAsync("/api/auth/login", new { usuario = "admin", password = ClaveAdmin });
        r.EnsureSuccessStatusCode();
        var token = (await r.Content.ReadFromJsonAsync<Login>())!.Token;
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return c;
    }

    /// <summary>Crea un usuario nuevo (con el rol VENDEDOR) para que cada prueba bloquee el suyo.</summary>
    public async Task<(int Id, string Username, string Password)> NuevoUsuarioAsync(HttpClient admin)
    {
        var n = Interlocked.Increment(ref _secuencia);
        var username = $"prueba{n}_{Guid.NewGuid():N}"[..20];
        const string password = "Clave123*";
        var roles = await admin.GetFromJsonAsync<List<Rol>>("/api/roles");
        var r = await admin.PostAsJsonAsync("/api/usuarios", new
        {
            nombre = "Prueba", apellido = $"Bloqueo {n}", email = $"{username}@prueba.bo", username, password,
            idRoles = new[] { roles!.First(x => x.Nombre == "VENDEDOR").IdRol }
        });
        r.EnsureSuccessStatusCode();
        var u = (await r.Content.ReadFromJsonAsync<Usuario>())!;
        return (u.IdUsuario, username, password);
    }

    /// <summary>Cambia la hora de fin del bloqueo directamente en la base (simula que pasó el tiempo).</summary>
    public async Task FijarBloqueoAsync(int idUsuario, DateTime? hasta)
    {
        await using var cn = new MySqlConnection(Conexion);
        await cn.OpenAsync();
        await using var cmd = new MySqlCommand("UPDATE usuario SET bloqueado_hasta = @h WHERE id_usuario = @id", cn);
        cmd.Parameters.AddWithValue("@h", hasta);
        cmd.Parameters.AddWithValue("@id", idUsuario);
        await cmd.ExecuteNonQueryAsync();
    }

    private static string RutaScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cosmos.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("No se encontró Cosmos.sln"),
                            "db", "db_cosmos_seguridad.sql");
    }

    public record Login(string Token);
    public record Rol(int IdRol, string Nombre);
    public record Usuario(int IdUsuario, string Username, DateTime? BloqueadoHasta);
}

[CollectionDefinition(Nombre)]
public class SeguridadCollection : ICollectionFixture<SeguridadFactory>
{
    public const string Nombre = "Seguridad (MySQL)";
}
