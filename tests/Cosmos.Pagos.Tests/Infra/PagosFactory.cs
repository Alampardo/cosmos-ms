using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Cosmos.Pagos.Clients;
using Cosmos.Pagos.Controllers;
using Cosmos.Pagos.Exceptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;

namespace Cosmos.Pagos.Tests.Infra;

/// <summary>
/// Cosmos.Pagos en memoria contra MySQL REAL (db_cosmos_pagos_test, creada con db/db_cosmos_pagos.sql).
/// Ventas se reemplaza por <see cref="VentasFalso"/>; la pasarela activa es la SIMULADA real y su
/// aviso (callback) llega a este mismo servidor de pruebas. RabbitMQ deshabilitado: los eventos se
/// leen de mensaje_saliente.
/// </summary>
public class PagosFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string BaseDatos = "db_cosmos_pagos_test";
    /// <summary>Servidor MySQL/MariaDB de pruebas (usuario con permiso para crear bases). Por defecto, XAMPP;
    /// con Docker: COSMOS_TEST_MYSQL="Server=127.0.0.1;Port=3307;User=root;Password=...;"</summary>
    public static readonly string Servidor = Environment.GetEnvironmentVariable("COSMOS_TEST_MYSQL") is { Length: > 0 } s
        ? (s.EndsWith(';') ? s : s + ";") : "Server=localhost;Port=3306;User=root;Password=;";
    public static string Conexion => $"{Servidor}Database={BaseDatos};";

    /// <summary>Base de ESTA fábrica (una subclase puede usar otra para correr en paralelo sin pisarse).</summary>
    protected virtual string NombreBase => BaseDatos;
    public string ConexionPropia => $"{Servidor}Database={NombreBase};";

    public VentasFalso Ventas { get; } = new();

    public async Task InitializeAsync()
    {
        var script = await File.ReadAllTextAsync(RutaScript());
        await using var cn = new MySqlConnection(Servidor);
        await cn.OpenAsync();
        await using var cmd = new MySqlCommand(script.Replace("db_cosmos_pagos", NombreBase), cn);
        await cmd.ExecuteNonQueryAsync();
    }

    public new Task DisposeAsync() => base.DisposeAsync().AsTask();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Pagos", ConexionPropia);
        builder.UseSetting("RabbitMq:Habilitado", "false");
        builder.UseSetting("Pasarela:Proveedor", "Simulada");
        builder.UseSetting("Pasarela:CallbackUrl", "http://localhost/api/pasarela/callback");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IVentasClient>();
            s.AddSingleton<IVentasClient>(sp =>
            {
                Ventas.Contexto = sp.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>();
                return Ventas;
            });
            // El aviso de la pasarela simulada entra a este mismo servidor en memoria.
            s.AddHttpClient(PasarelaSimuladaController.ClienteAvisos).ConfigurePrimaryHttpMessageHandler(() => Server.CreateHandler());
        });
    }

    public HttpClient Cliente(int idUsuario, params string[] permisos)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(idUsuario, permisos));
        return c;
    }

    public HttpClient Pasajero(int id) => Cliente(id, "PAGOS_REGISTRAR", "VENTAS_CREAR");
    public HttpClient Gestor() => Cliente(1, "PAGOS_REGISTRAR", "PAGOS_GESTIONAR");
    public HttpClient Anonimo() => CreateClient();

    private string Token(int idUsuario, string[] permisos)
    {
        var cfg = Services.GetRequiredService<IConfiguration>().GetSection("Jwt");
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, idUsuario.ToString()), new("username", $"usuario{idUsuario}"),
            new("email", $"u{idUsuario}@cosmos.test"), new("role", "PASAJERO")
        };
        claims.AddRange(permisos.Select(p => new Claim("permiso", p)));
        var token = new JwtSecurityToken(cfg["Issuer"], cfg["Audience"], claims, expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(cfg["Key"]!)), SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string RutaScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cosmos.sln"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new FileNotFoundException("No se encontró Cosmos.sln"), "db", "db_cosmos_pagos.sql");
    }
}

/// <summary>Ventas en memoria: cada prueba registra sus reservas (con dueño, estado, vencimiento y precios).</summary>
public class VentasFalso : IVentasClient
{
    private readonly ConcurrentDictionary<int, (ReservaVentas Reserva, int IdDueno)> _reservas = new();
    private int _ultimo = 100;
    public Microsoft.AspNetCore.Http.IHttpContextAccessor? Contexto { get; set; }

    public int Nueva(int idDueno, decimal precio, int asientos = 2, string estado = "PENDIENTE", int minutos = 15)
    {
        var id = Interlocked.Increment(ref _ultimo);
        _reservas[id] = (new ReservaVentas(id, "Santa Cruz de la Sierra", "Cochabamba", DateTime.Now.AddDays(1),
            new ClienteVentas($"CLI-{id}", "Ana", "Rojas", null, null), estado, DateTime.Now.AddMinutes(minutos),
            precio * asientos, null,
            Enumerable.Range(1, asientos).Select(n => new AsientoVentas((short)n, new PersonaVentas($"P{id}-{n}", "Pasajero", $"N{n}"), precio)).ToList()),
            idDueno);
        return id;
    }

    public void Vencer(int idReserva) =>
        _reservas[idReserva] = (_reservas[idReserva].Reserva with { ExpiraEn = DateTime.Now.AddMinutes(-1) }, _reservas[idReserva].IdDueno);

    public Task<ReservaVentas> ObtenerReservaAsync(int idReserva, CancellationToken ct = default)
    {
        // Ventas aplica sus reglas con el JWT reenviado: aquí, solo el dueño ve su reserva.
        if (!_reservas.TryGetValue(idReserva, out var r)) throw new NotFoundException($"No existe la reserva {idReserva}.");
        var sub = Contexto?.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (sub is not null && int.Parse(sub) != r.IdDueno) throw new ForbiddenException("No puede ver reservas de otros usuarios.");
        return Task.FromResult(r.Reserva);
    }
}
