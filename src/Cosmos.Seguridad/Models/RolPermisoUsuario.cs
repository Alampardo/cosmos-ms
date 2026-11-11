namespace Cosmos.Seguridad.Models;

public class RolPermisoUsuario
{
    public int IdRolPermisoUsuario { get; set; }
    public int IdUsuario { get; set; }
    public int IdRolPermiso { get; set; }
    public DateTime FechaAsignacion { get; set; } = DateTime.Now;

    public Usuario Usuario { get; set; } = null!;
    public RolPermiso RolPermiso { get; set; } = null!;
}
