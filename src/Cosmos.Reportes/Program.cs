using System.Text;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Reportes.Controllers;
using Cosmos.Reportes.Data;
using Cosmos.Reportes.Middleware;
using Cosmos.Reportes.Repositories;
using Cosmos.Reportes.Repositories.Interfaces;
using Cosmos.Reportes.Services;
using Cosmos.Reportes.Services.Interfaces;
using Cosmos.Reportes.Services.Manejadores;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MongoDB.Driver;

var builder = WebApplication.CreateBuilder(args);

// ---------- MongoDB: modelo de lectura (CQRS). No consulta las bases de los otros servicios. ----------
var conexion = builder.Configuration.GetConnectionString("Reportes")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Reportes");
builder.Services.Configure<MongoOptions>(builder.Configuration.GetSection(MongoOptions.Seccion));
builder.Services.AddSingleton<IMongoClient>(_ => new MongoClient(conexion));
builder.Services.AddSingleton(sp => new MongoContexto(
    sp.GetRequiredService<IMongoClient>(), sp.GetRequiredService<IOptions<MongoOptions>>().Value.BaseDatos));

// ---------- Capas ----------
builder.Services.AddScoped<ILecturaRepository, LecturaRepository>();
builder.Services.AddScoped<IEventosProcesadosRepository, EventosProcesadosRepository>();
builder.Services.AddScoped<IProyeccionService, ProyeccionService>();
builder.Services.AddScoped<IReporteService, ReporteService>();

// ---------- Eventos: solo consume (no publica). Cola reportes.eventos. ----------
builder.Services.AddConsumidorEventos(builder.Configuration, "cosmos.reportes", Colas.Reportes);
builder.Services.AddScoped<IManejadorEvento, ViajeProgramadoManejador>();
builder.Services.AddScoped<IManejadorEvento, BoletosEmitidosManejador>();
builder.Services.AddScoped<IManejadorEvento, BoletosAnuladosManejador>();
builder.Services.AddScoped<IManejadorEvento, PagoConfirmadoManejador>();
builder.Services.AddScoped<IManejadorEvento, BoletoReprogramadoManejador>();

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
    .AddPolicy(Politicas.VerReportes, p => p.RequireClaim("permiso", Politicas.PermisoVer));

// ---------- API ----------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Flota Cosmos - Reportes", Version = "v1" });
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

// Índices de las consultas por rango (idempotente). Si Mongo todavía no responde, el servicio arranca
// igual y se reintenta en la próxima consulta de /health.
try { await app.Services.GetRequiredService<MongoContexto>().CrearIndicesAsync(); }
catch (Exception ex) { app.Logger.LogWarning("No se pudieron crear los índices de MongoDB todavía: {Error}", ex.Message); }

app.UseMiddleware<ErrorHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { servicio = "Cosmos.Reportes", estado = "ok" }))
   .AllowAnonymous();

app.Run();

/// <summary>Visible para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
