using System.Text;
using System.Text.Json.Serialization;
using Cosmos.Mensajeria;
using Cosmos.Notificaciones.Controllers;
using Cosmos.Notificaciones.Data;
using Cosmos.Notificaciones.Middleware;
using Cosmos.Notificaciones.Repositories;
using Cosmos.Notificaciones.Repositories.Interfaces;
using Cosmos.Notificaciones.Services;
using Cosmos.Notificaciones.Services.Interfaces;
using Cosmos.Notificaciones.Services.Manejadores;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Base de datos propia (Pomelo). No consulta las bases de los otros servicios. ----------
var connStr = builder.Configuration.GetConnectionString("Notificaciones")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Notificaciones");
// Versión fija (no AutoDetect) para que el servicio arranque aunque MySQL aún no esté encendido.
var serverVersion = ServerVersion.Parse(builder.Configuration["MySqlServerVersion"] ?? "10.4.32-mariadb");
builder.Services.AddDbContext<NotificacionesDbContext>(opt => opt.UseMySql(connStr, serverVersion));

// ---------- Capas ----------
builder.Services.Configure<CorreoOptions>(builder.Configuration.GetSection(CorreoOptions.Seccion));
builder.Services.AddSingleton<SenalEnvio>();
builder.Services.AddScoped<INotificacionRepository, NotificacionRepository>();
builder.Services.AddScoped<IRegistroNotificaciones, RegistroNotificaciones>();
builder.Services.AddScoped<IEnvioCorreos, EnvioCorreos>();
builder.Services.AddScoped<INotificacionService, NotificacionService>();
builder.Services.AddSingleton<IEnviadorCorreo, EnviadorSmtp>();
if (builder.Configuration.GetValue($"{CorreoOptions.Seccion}:{nameof(CorreoOptions.EnvioAutomatico)}", true))
    builder.Services.AddHostedService<EnvioCorreosWorker>();

// ---------- Eventos: solo consume (no publica). Cola notificaciones.eventos. ----------
builder.Services.AddConsumidorEventos(builder.Configuration, "cosmos.notificaciones", Colas.Notificaciones);
builder.Services.AddScoped<IManejadorEvento, BoletosEmitidosManejador>();
builder.Services.AddScoped<IManejadorEvento, BoletosAnuladosManejador>();
builder.Services.AddScoped<IManejadorEvento, PagoConfirmadoManejador>();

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
    .AddPolicy(Politicas.VerNotificaciones, p => p.RequireClaim("permiso", Politicas.PermisoVer));

// ---------- API ----------
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Flota Cosmos - Notificaciones", Version = "v1" });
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
app.MapGet("/health", () => Results.Ok(new { servicio = "Cosmos.Notificaciones", estado = "ok" }))
   .AllowAnonymous();

app.Run();

/// <summary>Visible para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
