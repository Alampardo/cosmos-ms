namespace Cosmos.Seguridad.Models;

public class RolPermiso
{
    public int IdRolPermiso { get; set; }
    public int IdRol { get; set; }
    public int IdPermiso { get; set; }

    public Rol Rol { get; set; } = null!;
    public Permiso Permiso { get; set; } = null!;
    public ICollection<RolPermisoUsuario> RolPermisoUsuarios { get; set; } = new List<RolPermisoUsuario>();
}
