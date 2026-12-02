using System.Text;
using Cosmos.Seguridad.Controllers;
using Cosmos.Seguridad.Data;
using Cosmos.Seguridad.Middleware;
using Cosmos.Seguridad.Repositories;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services;
using Cosmos.Seguridad.Services.Interfaces;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------- Base de datos (Pomelo) ----------
var connStr = builder.Configuration.GetConnectionString("Seguridad")
    ?? throw new InvalidOperationException("Falta ConnectionStrings:Seguridad");
// Versión fija (no AutoDetect) para que el servicio arranque aunque MySQL aún no esté encendido.
var serverVersion = ServerVersion.Parse(builder.Configuration["MySqlServerVersion"] ?? "10.4.32-mariadb");
builder.Services.AddDbContext<SeguridadDbContext>(opt => opt.UseMySql(connStr, serverVersion));

// ---------- Capas ----------
builder.Services.AddScoped<IUsuarioRepository, UsuarioRepository>();
builder.Services.AddScoped<IRolRepository, RolRepository>();
builder.Services.AddScoped<IPermisoRepository, PermisoRepository>();

builder.Services.AddSingleton<IPasswordHasher, BCryptPasswordHasher>();
builder.Services.AddSingleton<ITokenService, TokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IUsuarioService, UsuarioService>();
builder.Services.AddScoped<IRolService, RolService>();
builder.Services.AddScoped<IPermisoService, PermisoService>();

// ---------- JWT ----------
var jwtSection = builder.Configuration.GetSection(JwtSettings.Seccion);
builder.Services.Configure<JwtSettings>(jwtSection);
builder.Services.Configure<BloqueoCuentaSettings>(builder.Configuration.GetSection(BloqueoCuentaSettings.Seccion));
var jwt = jwtSection.Get<JwtSettings>() ?? throw new InvalidOperationException("Falta la sección Jwt");
if (Encoding.UTF8.GetByteCount(jwt.Key) < 32)
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false; // conservar "sub", "role", "permiso" tal cual
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = CosmosClaims.Username,
            RoleClaimType = CosmosClaims.Rol
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Politicas.GestionarSeguridad, p => p.RequireClaim(CosmosClaims.Permiso, PermisosSistema.GestionarSeguridad));

// ---------- Invitados: límite de tokens por IP ----------
// Detrás del gateway la IP de la conexión es la del gateway: Ocelot manda la del cliente en
// X-Forwarded-For (ver ocelot.json). Solo el gateway está publicado, así que la cabecera es confiable.
var invitados = builder.Configuration.GetSection(InvitadoOptions.Seccion).Get<InvitadoOptions>() ?? new InvitadoOptions();
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.OnRejected = async (ctx, ct) =>
    {
        ctx.HttpContext.Response.ContentType = "application/problem+json";
        await ctx.HttpContext.Response.WriteAsJsonAsync(new
        {
            status = 429, title = "Demasiados pedidos",
            detail = "Se pidieron demasiadas compras sin cuenta desde esta conexión. Espere unos minutos o inicie sesión."
        }, ct);
    };
    o.AddPolicy(Invitado.Limite, http => RateLimitPartition.GetFixedWindowLimiter(
        (http.Request.Headers["X-Forwarded-For"].ToString().Split(',')[0].Trim() is { Length: > 0 } ip ? ip : null)
            ?? http.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = invitados.TokensPorIp,
            Window = TimeSpan.FromMinutes(invitados.VentanaMinutos),
            QueueLimit = 0
        }));
});

// ---------- API ----------
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "Flota Cosmos - Seguridad", Version = "v1" });
    var esquema = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Pegue solo el token (sin 'Bearer ').",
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
app.UseRateLimiter();
app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { servicio = "Cosmos.Seguridad", estado = "ok" }))
   .AllowAnonymous();

await DbSeeder.SembrarAdminAsync(app.Services);

app.Run();

/// <summary>Visible para WebApplicationFactory en las pruebas de integración.</summary>
public partial class Program;
