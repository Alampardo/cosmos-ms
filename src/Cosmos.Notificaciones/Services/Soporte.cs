using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Cosmos.Notificaciones.Services;

public class CorreoOptions
{
    public const string Seccion = "Correo";

    /// <summary>Servidor SMTP. En Docker, mail.correotecnoweb.com (lo resuelve el DNS Bind9 del perfil "correo").</summary>
    public string Servidor { get; set; } = "localhost";
    public int Puerto { get; set; } = 25;
    public string Remitente { get; set; } = "notificaciones@correotecnoweb.com";
    public string NombreRemitente { get; set; } = "Flota Cosmos";
    /// <summary>Dirección del frontend, para el enlace "Mis boletos" del correo.</summary>
    public string UrlFrontend { get; set; } = "http://localhost:4200";

    /// <summary>Espera antes del primer reintento; se duplica en cada fallo (5 s, 10 s, 20 s, ...).</summary>
    public int ReintentoBaseSegundos { get; set; } = 5;
    /// <summary>Tope de la espera entre reintentos. Nunca se deja de reintentar: el correo no se pierde.</summary>
    public int ReintentoMaxSegundos { get; set; } = 300;
    /// <summary>Cada cuánto revisa el enviador los pendientes si nadie lo despierta antes.</summary>
    public int IntervaloSegundos { get; set; } = 2;
    /// <summary>Tiempo máximo de una conversación SMTP (conectar y entregar).</summary>
    public int TimeoutSegundos { get; set; } = 15;
    /// <summary>false: no arranca el enviador en segundo plano (las pruebas lo ejecutan a mano).</summary>
    public bool EnvioAutomatico { get; set; } = true;

    /// <summary>Espera antes del reintento número <paramref name="intentos"/> + 1: base · 2^(intentos-1), con tope.</summary>
    public TimeSpan EsperaTras(int intentos)
    {
        var segundos = ReintentoBaseSegundos * Math.Pow(2, Math.Max(0, intentos - 1));
        return TimeSpan.FromSeconds(Math.Min(segundos, ReintentoMaxSegundos));
    }
}

/// <summary>Despierta al enviador cuando se registra un correo nuevo (sin esperar el intervalo).</summary>
public sealed class SenalEnvio
{
    private readonly SemaphoreSlim _senal = new(0, 1);

    public void Avisar()
    {
        try { _senal.Release(); } catch (SemaphoreFullException) { /* ya estaba avisado */ }
    }

    public Task<bool> EsperarAsync(TimeSpan maximo, CancellationToken ct) => _senal.WaitAsync(maximo, ct);
}

/// <summary>Usuario autenticado, armado desde los claims del JWT de Seguridad.</summary>
public record UsuarioActual(int Id, string Username)
{
    public static UsuarioActual Desde(ClaimsPrincipal user) => new(
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : 0,
        user.FindFirstValue("username") ?? "");
}
