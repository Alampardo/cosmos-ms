using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Exceptions;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;

namespace Cosmos.Seguridad.Services;

public class RolService(IRolRepository roles, IPermisoRepository permisos) : IRolService
{
    public async Task<List<RolDto>> ListarAsync() =>
        (await roles.ListarAsync()).Select(r => r.ToDto()).ToList();

    public async Task<RolDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<RolDto> CrearAsync(RolCreateDto dto)
    {
        var nombre = Normalizar(dto.Nombre);
        if (await roles.ExisteNombreAsync(nombre))
            throw new ConflictException($"Ya existe el rol '{nombre}'.");

        var rol = new Rol { Nombre = nombre, Descripcion = dto.Descripcion?.Trim(), Activo = true };
        foreach (var p in await ValidarPermisos(dto.IdPermisos))
            rol.RolPermisos.Add(new RolPermiso { IdPermiso = p.IdPermiso });

        await roles.AgregarAsync(rol);
        await roles.GuardarCambiosAsync();
        return (await Buscar(rol.IdRol)).ToDto();
    }

    public async Task<RolDto> ActualizarAsync(int id, RolUpdateDto dto)
    {
        var rol = await Buscar(id);
        var nombre = Normalizar(dto.Nombre);
        if (await roles.ExisteNombreAsync(nombre, id))
            throw new ConflictException($"Ya existe el rol '{nombre}'.");

        rol.Nombre = nombre;
        rol.Descripcion = dto.Descripcion?.Trim();
        rol.Activo = dto.Activo;
        await roles.GuardarCambiosAsync();
        return rol.ToDto();
    }

    /// <summary>
    /// Reemplaza el conjunto de permisos del rol. Los usuarios que ya tienen el rol
    /// reciben los permisos nuevos y pierden los quitados (cascada en rol_permiso_usuario).
    /// </summary>
    public async Task<RolDto> AsignarPermisosAsync(int id, AsignarPermisosDto dto)
    {
        var rol = await Buscar(id);
        var objetivo = (await ValidarPermisos(dto.IdPermisos)).Select(p => p.IdPermiso).ToHashSet();
        var usuariosConRol = await roles.ObtenerIdUsuariosConRolAsync(id);

        if (objetivo.Count == 0 && usuariosConRol.Count > 0)
            throw new BadRequestException(
                "No se puede dejar sin permisos un rol asignado a usuarios: quíteles el rol primero.");

        foreach (var rp in rol.RolPermisos.Where(rp => !objetivo.Contains(rp.IdPermiso)).ToList())
            rol.RolPermisos.Remove(rp);

        var actuales = rol.RolPermisos.Select(rp => rp.IdPermiso).ToHashSet();
        foreach (var idPermiso in objetivo.Where(p => !actuales.Contains(p)))
        {
            rol.RolPermisos.Add(new RolPermiso
            {
                IdPermiso = idPermiso,
                RolPermisoUsuarios = usuariosConRol
                    .Select(idU => new RolPermisoUsuario { IdUsuario = idU })
                    .ToList()
            });
        }

        await roles.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var rol = await Buscar(id);
        var usuariosConRol = await roles.ObtenerIdUsuariosConRolAsync(id);
        if (usuariosConRol.Count > 0)
            throw new ConflictException(
                $"El rol '{rol.Nombre}' está asignado a {usuariosConRol.Count} usuario(s); desactívelo o quíteselo primero.");

        roles.Eliminar(rol);
        await roles.GuardarCambiosAsync();
    }

    // ------------------------------------------------------------------

    private async Task<Rol> Buscar(int id) =>
        await roles.ObtenerPorIdAsync(id)
        ?? throw new NotFoundException($"No existe el rol {id}.");

    private static string Normalizar(string nombre) => nombre.Trim().ToUpperInvariant();

    private async Task<List<Permiso>> ValidarPermisos(IEnumerable<int> idPermisos)
    {
        var ids = idPermisos.Distinct().ToList();
        if (ids.Count == 0) return new();

        var encontrados = await permisos.ObtenerPorIdsAsync(ids);
        var faltantes = ids.Except(encontrados.Select(p => p.IdPermiso)).ToList();
        if (faltantes.Count > 0)
            throw new NotFoundException($"No existen los permisos: {string.Join(", ", faltantes)}.");
        return encontrados;
    }
}
