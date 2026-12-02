using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Models;

namespace Cosmos.Seguridad.Services;

public static class Mapeos
{
    /// <summary>Roles activos del usuario (requiere RolPermisoUsuarios → RolPermiso → Rol cargados).</summary>
    public static List<string> RolesActivos(this Usuario u) => u.RolPermisoUsuarios
        .Where(x => x.RolPermiso.Rol.Activo)
        .Select(x => x.RolPermiso.Rol.Nombre)
        .Distinct().OrderBy(x => x).ToList();

    /// <summary>
    /// Permisos efectivos: concedidos al usuario a través de roles activos.
    /// Si un mismo permiso llega por dos roles y solo se revocó en uno, sigue vigente.
    /// </summary>
    public static List<string> PermisosActivos(this Usuario u) => u.RolPermisoUsuarios
        .Where(x => x.Concedido && x.RolPermiso.Rol.Activo)
        .Select(x => x.RolPermiso.Permiso.Codigo)
        .Distinct().OrderBy(x => x).ToList();

    public static UsuarioDto ToDto(this Usuario u) => new(
        u.IdUsuario, u.Nombre, u.Apellido, u.Ci, u.Email, u.Username,
        u.Activo, u.FechaCreacion, u.UltimoAcceso, u.RolesActivos(), u.PermisosActivos(), u.Sucursal,
        u.Bloqueado(DateTime.Now) ? u.BloqueadoHasta : null);

    public static AccesoUsuarioDto ToAccesoDto(this RolPermisoUsuario x) => new(
        x.RolPermiso.IdRol, x.RolPermiso.Rol.Nombre,
        x.RolPermiso.IdPermiso, x.RolPermiso.Permiso.Codigo,
        x.Concedido, x.FechaAsignacion, x.FechaRevocacion);

    public static PermisoDto ToDto(this Permiso p) => new(p.IdPermiso, p.Codigo, p.Nombre, p.Descripcion);

    public static RolDto ToDto(this Rol r) => new(
        r.IdRol, r.Nombre, r.Descripcion, r.Activo,
        r.RolPermisos.Select(rp => rp.Permiso.ToDto()).OrderBy(p => p.Codigo).ToList());
}
