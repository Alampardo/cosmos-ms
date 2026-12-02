namespace Cosmos.Seguridad.Models;

public class Usuario
{
    public int IdUsuario { get; set; }
    public string Nombre { get; set; } = null!;
    public string Apellido { get; set; } = null!;
    public string? Ci { get; set; }
    /// <summary>Oficina o terminal donde trabaja (p. ej. "Terminal Bimodal Santa Cruz"). Viaja en el JWT y
    /// Ventas la copia en cada venta para el reporte por sucursal. Null en pasajeros.</summary>
    public string? Sucursal { get; set; }
    public string Email { get; set; } = null!;
    public string Username { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    public bool Activo { get; set; } = true;
    public DateTime FechaCreacion { get; set; } = DateTime.Now;
    public DateTime? UltimoAcceso { get; set; }
    /// <summary>Intentos fallidos seguidos desde el último inicio de sesión correcto.</summary>
    public int IntentosFallidos { get; set; }
    /// <summary>Si es posterior a la hora actual, la cuenta no puede iniciar sesión.</summary>
    public DateTime? BloqueadoHasta { get; set; }

    public bool Bloqueado(DateTime ahora) => BloqueadoHasta > ahora;

    public ICollection<RolPermisoUsuario> RolPermisoUsuarios { get; set; } = new List<RolPermisoUsuario>();
}
