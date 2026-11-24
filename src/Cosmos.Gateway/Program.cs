using System.Text;
using Cosmos.Gateway;
using Microsoft.IdentityModel.Tokens;
using Ocelot.DependencyInjection;
using Ocelot.Middleware;

var builder = WebApplication.CreateBuilder(args);

// ---------- Rutas (ocelot.json) ----------
// Los destinos se escriben por nombre lógico y se resuelven con la sección Servicios
// (appsettings.json en desarrollo; variables de entorno en Docker). Ver RutasOcelot.
builder.Configuration.AgregarRutasOcelot(builder.Configuration, Path.Combine(builder.Environment.ContentRootPath, "ocelot.json"));

// ---------- Autenticación: valida el JWT emitido por Cosmos.Seguridad ----------
// Solo autentica. La autorización (permisos) la sigue haciendo cada microservicio, así cada servicio
// queda protegido aunque se le llame directamente. El esquema "Bearer" es el que referencia
// AuthenticationOptions.AuthenticationProviderKeys en ocelot.json.
var jwt = builder.Configuration.GetSection("Jwt");
var jwtKey = jwt["Key"] ?? throw new InvalidOperationException("Falta Jwt:Key");
if (Encoding.UTF8.GetByteCount(jwtKey) < 32)
    throw new InvalidOperationException("Jwt:Key debe tener al menos 32 caracteres.");

builder.Services
    .AddAuthentication()
    .AddJwtBearer("Bearer", o =>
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

// ---------- CORS: solo el frontend Angular ----------
// Los microservicios ya no habilitan CORS: el navegador nunca les habla directamente, y si ambos
// respondieran con Access-Control-Allow-Origin la cabecera saldría duplicada y el navegador la rechazaría.
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(builder.Configuration.GetSection("Cors:Origenes").Get<string[]>() ?? ["http://localhost:4200"])
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddOcelot(builder.Configuration);

var app = builder.Build();

// CORS antes que Ocelot: responde las peticiones preflight (OPTIONS) sin reenviarlas.
app.UseCors();

// Health del propio gateway (Ocelot es terminal: todo lo que llegue hasta él se enruta o da 404).
app.Use(async (ctx, next) =>
{
    if (HttpMethods.IsGet(ctx.Request.Method) && ctx.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
    {
        await ctx.Response.WriteAsJsonAsync(new { servicio = "Cosmos.Gateway", estado = "ok" });
        return;
    }
    await next();
});

await app.UseOcelot();
await app.RunAsync();
