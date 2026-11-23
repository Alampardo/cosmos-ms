using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Exceptions;
using Cosmos.Pagos.Models;

namespace Cosmos.Pagos.Services;

/// <summary>Usuario autenticado, armado desde los claims del JWT de Seguridad.</summary>
public record UsuarioActual(int Id, string Username, string? Email, IReadOnlySet<string> Roles, IReadOnlySet<string> Permisos)
{
    public bool Tiene(string permiso) => Permisos.Contains(permiso);

    public static UsuarioActual Desde(ClaimsPrincipal user) => new(
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id : throw new ForbiddenException("Token sin identificador de usuario."),
        user.FindFirstValue("username") ?? "",
        user.FindFirstValue("email"),
        user.FindAll("role").Select(c => c.Value).ToHashSet(),
        user.FindAll("permiso").Select(c => c.Value).ToHashSet());
}

/// <summary>Permisos que emite Cosmos.Seguridad para este servicio.</summary>
public static class Permisos
{
    /// <summary>Pedir el cobro de una reserva propia y ver sus pagos (vendedores y pasajeros).</summary>
    public const string PagosRegistrar = "PAGOS_REGISTRAR";
    /// <summary>Ver pagos de cualquier usuario y procesar devoluciones.</summary>
    public const string PagosGestionar = "PAGOS_GESTIONAR";
}

public static class Mapeos
{
    public static DevolucionDto ToDto(this Devolucion d) =>
        new(d.IdDevolucion, d.IdPago, d.Monto, d.Motivo, d.Detalle, d.Estado, d.FechaRegistro, d.FechaProceso);

    public static PagoDto ToDto(this Pago p) => new(
        p.IdPago, p.IdReserva, p.Username, p.Monto, p.Moneda, p.Pasarela, p.Identificador, p.IdTransaccion,
        p.CodigoRecaudacion, p.UrlPasarela, p.Qr, p.Estado, p.Motivo, p.MontoAcreditado,
        p.Devoluciones.Sum(d => d.Monto), p.FechaCreacion, p.FechaExpiracion, p.FechaAcreditacion,
        p.Devoluciones.OrderBy(d => d.IdDevolucion).Select(d => d.ToDto()).ToList(),
        p.Estado == EstadoPago.PENDIENTE ? (int)Math.Max(0, Math.Floor((p.FechaExpiracion - DateTime.Now).TotalSeconds)) : 0);
}
