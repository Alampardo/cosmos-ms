using Cosmos.Seguridad.Data;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Seguridad.Repositories;

public class UsuarioRepository(SeguridadDbContext db) : IUsuarioRepository
{
    /// <summary>Usuario + sus accesos (rol y permiso de cada asignación).</summary>
    private IQueryable<Usuario> ConAccesos() => db.Usuarios
        .Include(u => u.RolPermisoUsuarios).ThenInclude(x => x.RolPermiso).ThenInclude(rp => rp.Rol)
        .Include(u => u.RolPermisoUsuarios).ThenInclude(x => x.RolPermiso).ThenInclude(rp => rp.Permiso)
        .AsSplitQuery();

    public Task<List<Usuario>> ListarAsync() =>
        ConAccesos().AsNoTracking().OrderBy(u => u.IdUsuario).ToListAsync();

    public Task<Usuario?> ObtenerPorIdAsync(int id) =>
        ConAccesos().FirstOrDefaultAsync(u => u.IdUsuario == id);

    public Task<Usuario?> ObtenerPorLoginAsync(string usernameOEmail) =>
        ConAccesos().FirstOrDefaultAsync(u => u.Username == usernameOEmail || u.Email == usernameOEmail);

    public Task<bool> ExisteAlgunoAsync() => db.Usuarios.AnyAsync();

    public Task<bool> ExisteEmailAsync(string email, int? excluirId = null) =>
        db.Usuarios.AnyAsync(u => u.Email == email && u.IdUsuario != excluirId);

    public Task<bool> ExisteUsernameAsync(string username, int? excluirId = null) =>
        db.Usuarios.AnyAsync(u => u.Username == username && u.IdUsuario != excluirId);

    public Task<bool> ExisteCiAsync(string ci, int? excluirId = null) =>
        db.Usuarios.AnyAsync(u => u.Ci == ci && u.IdUsuario != excluirId);

    public void SincronizarAccesos(Usuario usuario, IEnumerable<int> idRolPermisos)
    {
        var objetivo = idRolPermisos.ToHashSet();

        var aQuitar = usuario.RolPermisoUsuarios.Where(x => !objetivo.Contains(x.IdRolPermiso)).ToList();
        db.RolPermisoUsuarios.RemoveRange(aQuitar);
        foreach (var x in aQuitar) usuario.RolPermisoUsuarios.Remove(x);

        var actuales = usuario.RolPermisoUsuarios.Select(x => x.IdRolPermiso).ToHashSet();
        foreach (var id in objetivo.Where(id => !actuales.Contains(id)))
            usuario.RolPermisoUsuarios.Add(new RolPermisoUsuario { IdRolPermiso = id });
    }

    public async Task AgregarAsync(Usuario usuario) => await db.Usuarios.AddAsync(usuario);

    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}
