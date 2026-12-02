using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Cosmos.Ventas.Exceptions;

namespace Cosmos.Ventas.Services;

/// <summary>Usuario autenticado, armado desde los claims del JWT de Seguridad.</summary>
public record UsuarioActual(int Id, string Username, IReadOnlySet<string> Roles, IReadOnlySet<string> Permisos, string? Sucursal = null)
{
    public bool Tiene(string permiso) => Permisos.Contains(permiso);
    /// <summary>Compra sin cuenta (token de invitado de Seguridad: id negativo, rol INVITADO).</summary>
    public bool EsInvitado => Roles.Contains(RolInvitado);
    public const string RolInvitado = "INVITADO";

    public static UsuarioActual Desde(ClaimsPrincipal user) => new(
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id : throw new ForbiddenException("Token sin identificador de usuario."),
        user.FindFirstValue("username") ?? "",
        user.FindAll("role").Select(c => c.Value).ToHashSet(),
        user.FindAll("permiso").Select(c => c.Value).ToHashSet(),
        user.FindFirstValue("sucursal"));
}

/// <summary>Permisos que emite Cosmos.Seguridad para este servicio.</summary>
public static class Permisos
{
    public const string ViajesProgramar = "VIAJES_PROGRAMAR";
    public const string VentasCrear = "VENTAS_CREAR";     // vender boletos
    public const string VentasVer = "VENTAS_VER";
    public const string VentasAnular = "VENTAS_ANULAR";
    /// <summary>Cobrar en ventanilla (efectivo) y confirmar la venta sin pasar por Pagos.</summary>
    public const string VentasEfectivo = "VENTAS_EFECTIVO";
}

public class ReservasOptions
{
    public const string Seccion = "Reservas";
    /// <summary>Minutos que una reserva bloquea los asientos antes de expirar.</summary>
    public int MinutosExpiracion { get; set; } = 15;
    /// <summary>Cada cuánto corre el proceso que libera las reservas vencidas.</summary>
    public int IntervaloLimpiezaSegundos { get; set; } = 30;
    /// <summary>Asientos por reserva de un invitado (compra sin cuenta).</summary>
    public int MaxAsientosInvitado { get; set; } = 4;
}

public static class Dias
{
    private static readonly string[] Codigos = ["DOM", "LUN", "MAR", "MIE", "JUE", "VIE", "SAB"];
    /// <summary>Código de Catálogo (LUN..DOM) para el día de la semana de la fecha.</summary>
    public static string Codigo(DateOnly fecha) => Codigos[(int)fecha.DayOfWeek];
}
