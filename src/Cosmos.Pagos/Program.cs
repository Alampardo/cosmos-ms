using System.Text;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Pagos.Clients;
using Cosmos.Pagos.Controllers;
using Cosmos.Pagos.Data;
using Cosmos.Pagos.Middleware;
using Cosmos.Pagos.Pasarelas;
using Cosmos.Pagos.Repositories;
using Cosmos.Pagos.Repositories.Interfaces;
using Cosmos.Pagos.Services;
using Cosmos.Pagos.Services.Interfaces;
using Cosmos.Pagos.Services.Manejadores;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Base de datos (Pomelo) ----------
var connStr = builder.Configuration.GetConnectionString("Pagos")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Pagos");
var serverVersion = ServerVersion.Parse(builder.Configuration["MySqlServerVersion"] ?? "10.4.32-mariadb");
builder.Services.AddDbContext<PagosDbContext>(opt => opt.UseMySql(connStr, serverVersion));

// ---------- Ventas vía HttpClientFactory (de ahí sale el monto a cobrar) ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ReenviarTokenHandler>();
builder.Services.AddHttpClient<IVentasClient, VentasClient>(c =>
    {
        c.BaseAddress = new Uri(builder.Configuration["Servicios:Ventas"] ?? "http://localhost:5003/");
        c.Timeout = TimeSpan.FromSeconds(10);
    })
    .AddHttpMessageHandler<ReenviarTokenHandler>();

// ---------- Pasarela: se elige por configuración; el resto depende solo de IPasarelaPago ----------
builder.Services.Configure<PasarelaOptions>(builder.Configuration.GetSection(PasarelaOptions.Seccion));
builder.Services.Configure<LibelulaOptions>(builder.Configuration.GetSection(LibelulaOptions.Seccion));
var pasarelaActiva = builder.Configuration[$"{PasarelaOptions.Seccion}:Activa"] ?? "Simulada";
builder.Services.AddScoped<PasarelaSimulada>();
builder.Services.AddHttpClient<PasarelaLibelula>(c =>
{
    c.BaseAddress = new Uri(builder.Configuration[$"{LibelulaOptions.Seccion}:BaseUrl"] ?? "https://api.libelula.bo/");
    c.Timeout = TimeSpan.FromSeconds(20);
});
builder.Services.AddScoped<IPasarelaPago>(sp => pasarelaActiva.ToLowerInvariant() switch
{
    "simulada" => sp.GetRequiredService<PasarelaSimulada>(),
    "libelula" => sp.GetRequiredService<PasarelaLibelula>(),
    _ => throw new InvalidOperationException($"Pasarela:Activa desconocida: {pasarelaActiva} (Simulada | Libelula).")
});
if (pasarelaActiva.Equals("Libelula", StringComparison.OrdinalIgnoreCase) &&
    string.IsNullOrWhiteSpace(builder.Configuration[$"{LibelulaOptions.Seccion}:AppKey"]))
    throw new InvalidOperationException("Pasarela Libélula activa sin Pasarela:Libelula:AppKey.");
builder.Services.AddHttpClient(PasarelaSimuladaController.ClienteAvisos, c => c.Timeout = TimeSpan.FromSeconds(10));

// ---------- Capas ----------
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IPagoRepository, PagoRepository>();
builder.Services.AddScoped<IDevolucionRepository, DevolucionRepository>();
builder.Services.AddScoped<IPagoService, PagoService>();
builder.Services.AddScoped<IAcreditacionService, AcreditacionService>();
builder.Services.AddScoped<IDevolucionService, DevolucionService>();

// ---------- Eventos (RabbitMQ, SAGA por coreografía con Ventas) ----------
// Publica pago.confirmado / pago.rechazado vía outbox; consume venta.fallida / venta.boletos-anulados.
builder.Services.AddMensajeria<PagosDbContext>(builder.Configuration, "cosmos.pagos", Colas.Pagos);
builder.Services.AddScoped<IManejadorEvento, VentaFallidaManejador>();
builder.Services.AddScoped<IManejadorEvento, BoletosAnuladosManejador>();

// ---------- JWT emitido por Cosmos.Seguridad ----------
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"] ?? throw new InvalidOperationException("Falta Jwt:Key");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt["Issuer"],
            ValidateAudience = true,
            ValidAudience = jwt["Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "username",
            RoleClaimType = "role"
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Politicas.RegistrarPago, p => p.RequireClaim("permiso", Permisos.PagosRegistrar))
    .AddPolicy(Politicas.GestionarPagos, p => p.RequireClaim("permiso", Permisos.PagosGestionar));

// ---------- API ----------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Flota Cosmos - Pagos", Version = "v1" });
    var esquema = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Token obtenido en Cosmos.Seguridad (POST /api/auth/login). Péguelo sin 'Bearer '.",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    c.AddSecurityDefinition("Bearer", esquema);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement { [esquema] = Array.Empty<string>() });
});

var app = builder.Build();

app.UseMiddleware<ErrorHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { servicio = "Cosmos.Pagos", estado = "ok", pasarela = pasarelaActiva }))
   .AllowAnonymous();

app.Run();

/// <summary>Visible para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
