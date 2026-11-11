namespace Cosmos.Seguridad.Models;

public class RolPermisoUsuario
{
    public int IdRolPermisoUsuario { get; set; }
    public int IdUsuario { get; set; }
    public int IdRolPermiso { get; set; }

    /// <summary>False = permiso del rol revocado solo para este usuario.</summary>
    public bool Concedido { get; set; } = true;
    public DateTime FechaAsignacion { get; set; } = DateTime.Now;
    public DateTime? FechaRevocacion { get; set; }

    public Usuario Usuario { get; set; } = null!;
    public RolPermiso RolPermiso { get; set; } = null!;
}
