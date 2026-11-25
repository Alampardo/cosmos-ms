using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Cosmos.Mensajeria;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

namespace Cosmos.Reportes.Tests.Infra;

/// <summary>
/// Cosmos.Reportes en memoria contra MongoDB REAL (el del perfil "reportes" de docker compose, publicado en
/// 127.0.0.1:27018). Cada fábrica usa una base propia que se borra al terminar. RabbitMQ deshabilitado:
/// los manejadores se invocan como lo hace el consumidor (mismo DI, mismo sobre).
/// </summary>
public class ReportesFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    /// <summary>Usuario administrador de MongoDB (crea y borra bases de prueba).</summary>
    public static readonly string Conexion = Environment.GetEnvironmentVariable("COSMOS_TEST_MONGO") is { Length: > 0 } c
        ? c : "mongodb://cosmos:cambiar-mongo@127.0.0.1:27018/?authSource=admin";

    public string BaseDatos { get; } = "cosmos_reportes_test_" + Guid.NewGuid().ToString("N")[..8];

    public Task InitializeAsync() => Task.CompletedTask;

    public new async Task DisposeAsync()
    {
        await new MongoClient(Conexion).DropDatabaseAsync(BaseDatos);
        await base.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Reportes", Conexion);
        builder.UseSetting("Mongo:BaseDatos", BaseDatos);
        builder.UseSetting("RabbitMq:Habilitado", "false");
    }

    /// <summary>Aplica un evento con el manejador registrado, igual que ConsumidorEventos. Devuelve el sobre.</summary>
    public async Task<Sobre> Publicar<T>(string tipo, T datos, Sobre? repetir = null)
    {
        var sobre = repetir ?? Sobre.Leer(Encoding.UTF8.GetBytes(Sobre.Crear(tipo, "pruebas", datos).Serializar()))!;
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetServices<IManejadorEvento>().Single(m => m.Tipo == tipo).ManejarAsync(sobre, CancellationToken.None);
        return sobre;
    }

    public IMongoDatabase Base => Services.GetRequiredService<IMongoClient>().GetDatabase(BaseDatos);

    public HttpClient Cliente(params string[] permisos)
    {
        var cfg = Services.GetRequiredService<IConfiguration>().GetSection("Jwt");
        var claims = new List<Claim> { new(JwtRegisteredClaimNames.Sub, "1"), new("username", "admin") };
        claims.AddRange(permisos.Select(p => new Claim("permiso", p)));
        var token = new JwtSecurityToken(cfg["Issuer"], cfg["Audience"], claims, expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Key"]!)), SecurityAlgorithms.HmacSha256));
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        return c;
    }
}
