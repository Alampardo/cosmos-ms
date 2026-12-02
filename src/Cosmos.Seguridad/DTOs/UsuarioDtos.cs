using System.ComponentModel.DataAnnotations;

namespace Cosmos.Seguridad.DTOs;

public record UsuarioDto(
    int IdUsuario,
    string Nombre,
    string Apellido,
    string? Ci,
    string Email,
    string Username,
    bool Activo,
    DateTime FechaCreacion,
    DateTime? UltimoAcceso,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permisos,
    string? Sucursal,
    /// <summary>Hora hasta la que la cuenta está bloqueada por intentos fallidos; null si no está bloqueada.</summary>
    DateTime? BloqueadoHasta = null);

public class UsuarioCreateDto
{
    [Required, MaxLength(100)] public string Nombre { get; set; } = null!;
    [Required, MaxLength(100)] public string Apellido { get; set; } = null!;
    [MaxLength(20)] public string? Ci { get; set; }
    /// <summary>Oficina o terminal donde vende (opcional). Se usa en el reporte de ventas por sucursal.</summary>
    [MaxLength(80)] public string? Sucursal { get; set; }
    [Required, EmailAddress, MaxLength(150)] public string Email { get; set; } = null!;
    [Required, MinLength(3), MaxLength(50)] public string Username { get; set; } = null!;
    [Required, MinLength(6), MaxLength(100)] public string Password { get; set; } = null!;

    /// <summary>Roles a asignar al crear (opcional).</summary>
    public List<int> IdRoles { get; set; } = new();
}

public class UsuarioUpdateDto
{
    [Required, MaxLength(100)] public string Nombre { get; set; } = null!;
    [Required, MaxLength(100)] public string Apellido { get; set; } = null!;
    [MaxLength(20)] public string? Ci { get; set; }
    /// <summary>Oficina o terminal donde vende (opcional). Se usa en el reporte de ventas por sucursal.</summary>
    [MaxLength(80)] public string? Sucursal { get; set; }
    [Required, EmailAddress, MaxLength(150)] public string Email { get; set; } = null!;
    [Required, MinLength(3), MaxLength(50)] public string Username { get; set; } = null!;
    public bool Activo { get; set; } = true;
}

public class CambiarPasswordDto
{
    [Required, MinLength(6), MaxLength(100)] public string NuevaPassword { get; set; } = null!;
}

public class AsignarRolesDto
{
    [Required] public List<int> IdRoles { get; set; } = new();
}

/// <summary>Estado de un permiso de uno de los roles del usuario.</summary>
public record AccesoUsuarioDto(
    int IdRol,
    string Rol,
    int IdPermiso,
    string Permiso,
    bool Concedido,
    DateTime FechaAsignacion,
    DateTime? FechaRevocacion);

/// <summary>Identifica un permiso dentro de uno de los roles del usuario.</summary>
public class AccesoRefDto
{
    [Required, Range(1, int.MaxValue)] public int IdRol { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdPermiso { get; set; }
}
