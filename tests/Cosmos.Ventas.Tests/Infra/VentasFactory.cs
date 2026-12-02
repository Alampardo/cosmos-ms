using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Cosmos.Ventas.Clients;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;

namespace Cosmos.Ventas.Tests.Infra;

/// <summary>
/// Levanta Cosmos.Ventas en memoria contra MySQL REAL (base db_cosmos_ventas_test, creada
/// con el mismo db/db_cosmos_ventas.sql). Los bloqueos FOR UPDATE y el índice único son
/// los del motor, no simulados. Catálogo se reemplaza por <see cref="CatalogoFalso"/>.
/// </summary>
public class VentasFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BaseDatos = "db_cosmos_ventas_test";
    /// <summary>Servidor MySQL/MariaDB de pruebas (usuario con permiso para crear bases). Por defecto, XAMPP;
    /// con Docker: COSMOS_TEST_MYSQL="Server=127.0.0.1;Port=3307;User=root;Password=...;"</summary>
    public static readonly string Servidor = Environment.GetEnvironmentVariable("COSMOS_TEST_MYSQL") is { Length: > 0 } s
        ? (s.EndsWith(';') ? s : s + ";") : "Server=localhost;Port=3306;User=root;Password=;";
    public static string Conexion => $"{Servidor}Database={BaseDatos};";

    public CatalogoFalso Catalogo { get; } = new();
    private int _diasOffset;

    public async Task InitializeAsync()
    {
        var script = await File.ReadAllTextAsync(RutaScript());
        await using var cn = new MySqlConnection(Servidor);
        await cn.OpenAsync();
        await using var cmd = new MySqlCommand(script.Replace("db_cosmos_ventas", BaseDatos), cn);
        await cmd.ExecuteNonQueryAsync();
    }

    public new Task DisposeAsync() => base.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        // UseSetting (y no ConfigureAppConfiguration): Program.cs lee la cadena antes de Build().
        builder.UseSetting("ConnectionStrings:Ventas", Conexion);
        // Sin broker: los eventos quedan en mensaje_saliente y las pruebas los leen de ahí;
        // los manejadores de pago.* se invocan directamente.
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<ICatalogoClient>();
            s.AddSingleton<ICatalogoClient>(Catalogo);
        });
    }

    /// <summary>Fecha distinta para cada viaje de prueba (evita choques de horario/bus entre pruebas).</summary>
    public DateOnly NuevaFecha() =>
        DateOnly.FromDateTime(DateTime.Today).AddDays(Interlocked.Increment(ref _diasOffset));

    public HttpClient Cliente(int idUsuario, string username, string[] roles, string[] permisos, string? sucursal = null)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(idUsuario, username, roles, permisos, sucursal));
        return c;
    }

    /// <summary>Como el admin que siembra Seguridad: con sucursal, porque sin ella no se cobra en efectivo.</summary>
    public HttpClient Admin() => Cliente(1, "admin", ["ADMIN"],
        ["CATALOGO_GESTIONAR", "VIAJES_PROGRAMAR", "VENTAS_CREAR", "VENTAS_VER", "VENTAS_ANULAR", "VENTAS_EFECTIVO", "CLIENTES_GESTIONAR", "PAGOS_REGISTRAR"], "Terminal Santa Cruz");

    public HttpClient Vendedor(int id, string? sucursal = "Terminal Santa Cruz") => Cliente(id, $"vendedor{id}", ["VENDEDOR"],
        ["CATALOGO_VER", "VENTAS_CREAR", "VENTAS_VER", "VENTAS_EFECTIVO", "CLIENTES_GESTIONAR", "PAGOS_REGISTRAR"], sucursal);

    /// <summary>Compra sin cuenta: como el token de invitado de Seguridad (id negativo, rol INVITADO).</summary>
    public HttpClient Invitado(int id) => Cliente(id, $"invitado{-id}", ["INVITADO"], ["VENTAS_CREAR", "PAGOS_REGISTRAR"]);

    public HttpClient Pasajero(int id) => Cliente(id, $"pasajero{id}", ["PASAJERO"],
        ["CATALOGO_VER", "VENTAS_CREAR", "PAGOS_REGISTRAR"]);

    /// <summary>JWT firmado con la misma clave/emisor/audiencia que usa Seguridad (appsettings de Ventas).</summary>
    private string Token(int idUsuario, string username, string[] roles, string[] permisos, string? sucursal)
    {
        var cfg = Services.GetRequiredService<IConfiguration>().GetSection("Jwt");
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, idUsuario.ToString()), new("username", username) };
        claims.AddRange(roles.Select(r => new Claim("role", r)));
        claims.AddRange(permisos.Select(p => new Claim("permiso", p)));
        if (sucursal is not null) claims.Add(new Claim("sucursal", sucursal));
        var token = new JwtSecurityToken(cfg["Issuer"], cfg["Audience"], claims,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Key"]!)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string RutaScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cosmos.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("No se encontró Cosmos.sln"),
                            "db", "db_cosmos_ventas.sql");
    }
}

/// <summary>Todas las clases de prueba comparten UNA base db_cosmos_ventas_test (se crea una vez).</summary>
[CollectionDefinition(Nombre)]
public class VentasCollection : ICollectionFixture<VentasFactory>
{
    public const string Nombre = "Ventas (MySQL)";
}
