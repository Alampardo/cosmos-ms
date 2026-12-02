using System.Text;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Ventas.Services.Manejadores;
using Cosmos.Ventas.Clients;
using Cosmos.Ventas.Controllers;
using Cosmos.Ventas.Data;
using Cosmos.Ventas.Middleware;
using Cosmos.Ventas.Repositories;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Base de datos (Pomelo) ----------
var connStr = builder.Configuration.GetConnectionString("Ventas")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Ventas");
var serverVersion = ServerVersion.Parse(builder.Configuration["MySqlServerVersion"] ?? "10.4.32-mariadb");
builder.Services.AddDbContext<VentasDbContext>(opt => opt.UseMySql(connStr, serverVersion));

// ---------- Catálogo vía HttpClientFactory (cliente tipado) ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ReenviarTokenHandler>();
builder.Services.AddHttpClient<ICatalogoClient, CatalogoClient>(c =>
    {
        c.BaseAddress = new Uri(builder.Configuration["Servicios:Catalogo"] ?? "http://localhost:5002/");
        c.Timeout = TimeSpan.FromSeconds(10);
    })
    .AddHttpMessageHandler<ReenviarTokenHandler>();

// ---------- Capas ----------
builder.Services.Configure<ReservasOptions>(builder.Configuration.GetSection(ReservasOptions.Seccion));
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
builder.Services.AddScoped<IViajeRepository, ViajeRepository>();
builder.Services.AddScoped<IReservaRepository, ReservaRepository>();
builder.Services.AddScoped<IPersonaRepository, PersonaRepository>();
builder.Services.AddScoped<IVentaRepository, VentaRepository>();
builder.Services.AddScoped<IClienteRepository, ClienteRepository>();

builder.Services.AddScoped<IViajeService, ViajeService>();
builder.Services.AddScoped<IReservaService, ReservaService>();
builder.Services.AddScoped<IConfirmacionVentaService, ConfirmacionVentaService>();
builder.Services.AddScoped<IVentaService, VentaService>();
builder.Services.AddScoped<IClienteService, ClienteService>();
builder.Services.AddHostedService<ExpiracionReservasWorker>();

// ---------- Eventos (RabbitMQ, SAGA por coreografía con Pagos) ----------
// Publica venta.fallida / venta.boletos-anulados vía outbox; consume pago.confirmado / pago.rechazado.
builder.Services.AddMensajeria<VentasDbContext>(builder.Configuration, "cosmos.ventas", Colas.Ventas);
builder.Services.AddScoped<IManejadorEvento, PagoConfirmadoManejador>();
builder.Services.AddScoped<IManejadorEvento, PagoRechazadoManejador>();

// ---------- JWT emitido por Cosmos.Seguridad ----------
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"] ?? throw new InvalidOperationException("Falta Jwt:Key");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // claims tal como los emite Seguridad: sub, role, permiso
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
    .AddPolicy(Politicas.ProgramarViajes, p => p.RequireClaim("permiso", Permisos.ViajesProgramar))
    .AddPolicy(Politicas.Vender, p => p.RequireClaim("permiso", Permisos.VentasCrear))
    .AddPolicy(Politicas.Anular, p => p.RequireClaim("permiso", Permisos.VentasAnular))
    .AddPolicy(Politicas.ConfirmarDirecto, p => p.RequireClaim("permiso", Permisos.VentasEfectivo))
    .AddPolicy(Politicas.GestionarClientes, p => p.RequireClaim("permiso", Permisos.ClientesGestionar));

// ---------- API ----------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Flota Cosmos - Ventas", Version = "v1" });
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
app.MapGet("/health", () => Results.Ok(new { servicio = "Cosmos.Ventas", estado = "ok" }))
   .AllowAnonymous();

app.Run();

/// <summary>Visible para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
