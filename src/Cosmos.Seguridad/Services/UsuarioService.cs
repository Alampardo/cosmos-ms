using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Exceptions;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;

namespace Cosmos.Seguridad.Services;

public class UsuarioService(
    IUsuarioRepository usuarios,
    IRolRepository roles,
    IPasswordHasher hasher) : IUsuarioService
{
    public async Task<List<UsuarioDto>> ListarAsync() =>
        (await usuarios.ListarAsync()).Select(u => u.ToDto()).ToList();

    public async Task<UsuarioDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<UsuarioDto> CrearAsync(UsuarioCreateDto dto)
    {
        var email = dto.Email.Trim().ToLowerInvariant();
        var username = dto.Username.Trim();
        var ci = string.IsNullOrWhiteSpace(dto.Ci) ? null : dto.Ci.Trim();
        await ValidarUnicos(email, username, ci, null);

        var usuario = new Usuario
        {
            Nombre = dto.Nombre.Trim(),
            Apellido = dto.Apellido.Trim(),
            Ci = ci,
            Sucursal = string.IsNullOrWhiteSpace(dto.Sucursal) ? null : dto.Sucursal.Trim(),
            Email = email,
            Username = username,
            PasswordHash = hasher.Hash(dto.Password),
            Activo = true,
            FechaCreacion = DateTime.Now
        };

        foreach (var idRp in await ResolverRolPermisos(dto.IdRoles))
            usuario.RolPermisoUsuarios.Add(new RolPermisoUsuario { IdRolPermiso = idRp });

        await usuarios.AgregarAsync(usuario);
        await usuarios.GuardarCambiosAsync();
        return (await Buscar(usuario.IdUsuario)).ToDto();
    }

    public async Task<UsuarioDto> ActualizarAsync(int id, UsuarioUpdateDto dto, int idUsuarioActual)
    {
        var usuario = await Buscar(id);
        var email = dto.Email.Trim().ToLowerInvariant();
        var username = dto.Username.Trim();
        var ci = string.IsNullOrWhiteSpace(dto.Ci) ? null : dto.Ci.Trim();
        await ValidarUnicos(email, username, ci, id);

        if (!dto.Activo && id == idUsuarioActual)
            throw new BadRequestException("No puede desactivar su propio usuario.");

        usuario.Nombre = dto.Nombre.Trim();
        usuario.Apellido = dto.Apellido.Trim();
        usuario.Ci = ci;
        usuario.Sucursal = string.IsNullOrWhiteSpace(dto.Sucursal) ? null : dto.Sucursal.Trim();
        usuario.Email = email;
        usuario.Username = username;
        usuario.Activo = dto.Activo;

        await usuarios.GuardarCambiosAsync();
        return usuario.ToDto();
    }

    public async Task CambiarPasswordAsync(int id, CambiarPasswordDto dto)
    {
        var usuario = await Buscar(id);
        usuario.PasswordHash = hasher.Hash(dto.NuevaPassword);
        await usuarios.GuardarCambiosAsync();
    }

    public async Task<UsuarioDto> AsignarRolesAsync(int id, AsignarRolesDto dto)
    {
        var usuario = await Buscar(id);
        usuarios.SincronizarAccesos(usuario, await ResolverRolPermisos(dto.IdRoles));
        await usuarios.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task<List<AccesoUsuarioDto>> ListarAccesosAsync(int id) => Accesos(await Buscar(id));

    public async Task<List<AccesoUsuarioDto>> CambiarAccesoAsync(int id, AccesoRefDto dto, bool conceder, int idUsuarioActual)
    {
        var usuario = await Buscar(id);

        var fila = usuario.RolPermisoUsuarios.FirstOrDefault(x =>
            x.RolPermiso.IdRol == dto.IdRol && x.RolPermiso.IdPermiso == dto.IdPermiso);

        if (fila is null)
        {
            if (usuario.RolPermisoUsuarios.All(x => x.RolPermiso.IdRol != dto.IdRol))
                throw new NotFoundException($"El usuario {id} no tiene asignado el rol {dto.IdRol}.");
            throw new NotFoundException($"El rol {dto.IdRol} no incluye el permiso {dto.IdPermiso}.");
        }

        if (fila.Concedido == conceder) return Accesos(usuario); // ya estaba así: idempotente

        fila.Concedido = conceder;
        fila.FechaRevocacion = conceder ? null : DateTime.Now;

        // Evita que un administrador se quite a sí mismo la gestión de seguridad.
        if (!conceder && id == idUsuarioActual &&
            !usuario.PermisosActivos().Contains(PermisosSistema.GestionarSeguridad))
            throw new BadRequestException(
                $"No puede revocarse a sí mismo {PermisosSistema.GestionarSeguridad}: perdería el acceso a esta gestión.");

        await usuarios.GuardarCambiosAsync();
        return Accesos(usuario);
    }

    public async Task DesactivarAsync(int id, int idUsuarioActual)
    {
        if (id == idUsuarioActual)
            throw new BadRequestException("No puede desactivar su propio usuario.");

        var usuario = await Buscar(id);
        usuario.Activo = false;
        await usuarios.GuardarCambiosAsync();
    }

    /// <summary>HU08: el administrador quita el bloqueo por intentos fallidos antes de que venza.</summary>
    public async Task<UsuarioDto> DesbloquearAsync(int id)
    {
        var usuario = await Buscar(id);
        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
        await usuarios.GuardarCambiosAsync();
        return usuario.ToDto();
    }

    // ------------------------------------------------------------------

    private async Task<Usuario> Buscar(int id) =>
        await usuarios.ObtenerPorIdAsync(id)
        ?? throw new NotFoundException($"No existe el usuario {id}.");

    private static List<AccesoUsuarioDto> Accesos(Usuario u) => u.RolPermisoUsuarios
        .Select(x => x.ToAccesoDto())
        .OrderBy(a => a.Rol).ThenBy(a => a.Permiso)
        .ToList();

    private async Task ValidarUnicos(string email, string username, string? ci, int? excluirId)
    {
        if (await usuarios.ExisteEmailAsync(email, excluirId))
            throw new ConflictException($"El email '{email}' ya está registrado.");
        if (await usuarios.ExisteUsernameAsync(username, excluirId))
            throw new ConflictException($"El username '{username}' ya está registrado.");
        if (ci is not null && await usuarios.ExisteCiAsync(ci, excluirId))
            throw new ConflictException($"El CI '{ci}' ya está registrado.");
    }

    /// <summary>
    /// Convierte una lista de roles en los id_rol_permiso que deben asignarse al usuario
    /// (una fila de rol_permiso_usuario por cada permiso de cada rol).
    /// </summary>
    private async Task<List<int>> ResolverRolPermisos(IEnumerable<int> idRoles)
    {
        var ids = idRoles.Distinct().ToList();
        if (ids.Count == 0) return new();

        var encontrados = await roles.ObtenerPorIdsAsync(ids);
        var faltantes = ids.Except(encontrados.Select(r => r.IdRol)).ToList();
        if (faltantes.Count > 0)
            throw new NotFoundException($"No existen los roles: {string.Join(", ", faltantes)}.");

        var inactivo = encontrados.FirstOrDefault(r => !r.Activo);
        if (inactivo is not null)
            throw new BadRequestException($"El rol '{inactivo.Nombre}' está inactivo.");

        var vacio = encontrados.FirstOrDefault(r => r.RolPermisos.Count == 0);
        if (vacio is not null)
            throw new BadRequestException($"El rol '{vacio.Nombre}' no tiene permisos; asígnele al menos uno antes.");

        return encontrados.SelectMany(r => r.RolPermisos).Select(rp => rp.IdRolPermiso).ToList();
    }
}
