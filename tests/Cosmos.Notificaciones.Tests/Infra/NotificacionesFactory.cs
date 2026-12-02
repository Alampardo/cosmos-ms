using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Cosmos.Notificaciones.Services.Interfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;

namespace Cosmos.Notificaciones.Tests.Infra;

/// <summary>
/// Levanta Cosmos.Notificaciones en memoria contra MySQL REAL (base db_cosmos_notificaciones_test, creada
/// con el mismo db/db_cosmos_notificaciones.sql): la restricción UNIQUE de id_evento es la del motor.
/// Sin RabbitMQ (los manejadores se invocan directamente), sin el enviador en segundo plano (las pruebas
/// llaman a ProcesarPendientesAsync con la hora que quieren) y con un servidor de correo falso.
/// </summary>
public class NotificacionesFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BaseDatos = "db_cosmos_notificaciones_test";
    /// <summary>Igual que en Cosmos.Ventas.Tests: XAMPP por defecto; con Docker,
    /// COSMOS_TEST_MYSQL="Server=127.0.0.1;Port=3307;User=root;Password=...;"</summary>
    public static readonly string Servidor = Environment.GetEnvironmentVariable("COSMOS_TEST_MYSQL") is { Length: > 0 } s
        ? (s.EndsWith(';') ? s : s + ";") : "Server=localhost;Port=3306;User=root;Password=;";
    public static string Conexion => $"{Servidor}Database={BaseDatos};";

    public CorreoFalso Correo { get; } = new();

    public async Task InitializeAsync()
    {
        var script = await File.ReadAllTextAsync(RutaScript());
        await using var cn = new MySqlConnection(Servidor);
        await cn.OpenAsync();
        await using var cmd = new MySqlCommand(
            $"DROP DATABASE IF EXISTS {BaseDatos};\n" + script.Replace("db_cosmos_notificaciones", BaseDatos), cn);
        await cmd.ExecuteNonQueryAsync();
    }

    public new Task DisposeAsync() => base.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Notificaciones", Conexion);
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("Correo:EnvioAutomatico", "false");
        builder.UseSetting("Correo:ReintentoBaseSegundos", "5");
        builder.UseSetting("Correo:ReintentoMaxSegundos", "60");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IEnviadorCorreo>();
            s.AddSingleton<IEnviadorCorreo>(Correo);
        });
    }

    public HttpClient Cliente(params string[] permisos)
    {
        var c = CreateClient();
        var cfg = Services.GetRequiredService<IConfiguration>().GetSection("Jwt");
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, "1"), new("username", "prueba") };
        claims.AddRange(permisos.Select(p => new Claim("permiso", p)));
        var token = new JwtSecurityToken(cfg["Issuer"], cfg["Audience"], claims, expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Key"]!)), SecurityAlgorithms.HmacSha256));
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return c;
    }

    private static string RutaScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cosmos.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("No se encontró Cosmos.sln"),
                            "db", "db_cosmos_notificaciones.sql");
    }
}

/// <summary>
/// Servidor de correo falso. Guarda lo entregado; con <see cref="FallarProximos"/> simula que no responde
/// (lanza la misma clase de error que MailKit cuando no puede conectarse).
/// </summary>
public class CorreoFalso : IEnviadorCorreo
{
    private int _fallar;
    public ConcurrentBag<CorreoSaliente> Entregados { get; } = new();
    public int Llamadas;

    public void FallarProximos(int n) => Interlocked.Exchange(ref _fallar, n);

    public Task EnviarAsync(CorreoSaliente correo, CancellationToken ct)
    {
        Interlocked.Increment(ref Llamadas);
        if (Interlocked.Decrement(ref _fallar) >= 0)
            throw new System.Net.Sockets.SocketException((int)System.Net.Sockets.SocketError.ConnectionRefused);
        Interlocked.Exchange(ref _fallar, 0);
        Entregados.Add(correo);
        return Task.CompletedTask;
    }

    public int EntregadosA(string para, string contiene) =>
        Entregados.Count(c => c.Para == para && c.Texto.Contains(contiene));
}

[CollectionDefinition(Nombre)]
public class NotificacionesCollection : ICollectionFixture<NotificacionesFactory>
{
    public const string Nombre = "Notificaciones (MySQL)";
}
