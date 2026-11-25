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

    public ICollection<RolPermisoUsuario> RolPermisoUsuarios { get; set; } = new List<RolPermisoUsuario>();
}
