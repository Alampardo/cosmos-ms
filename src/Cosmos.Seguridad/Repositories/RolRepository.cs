using Cosmos.Seguridad.Data;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Seguridad.Repositories;

public class RolRepository(SeguridadDbContext db) : IRolRepository
{
    private IQueryable<Rol> ConPermisos() =>
        db.Roles.Include(r => r.RolPermisos).ThenInclude(rp => rp.Permiso);

    public Task<List<Rol>> ListarAsync() =>
        ConPermisos().AsNoTracking().OrderBy(r => r.IdRol).ToListAsync();

    public Task<Rol?> ObtenerPorIdAsync(int id) =>
        ConPermisos().FirstOrDefaultAsync(r => r.IdRol == id);

    public Task<Rol?> ObtenerPorNombreAsync(string nombre) =>
        ConPermisos().FirstOrDefaultAsync(r => r.Nombre == nombre);

    public Task<List<Rol>> ObtenerPorIdsAsync(IEnumerable<int> ids)
    {
        var lista = ids.Distinct().ToList();
        return ConPermisos().Where(r => lista.Contains(r.IdRol)).ToListAsync();
    }

    public Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null) =>
        db.Roles.AnyAsync(r => r.Nombre == nombre && r.IdRol != excluirId);

    public Task<List<int>> ObtenerIdUsuariosConRolAsync(int idRol) =>
        db.RolPermisoUsuarios
          .Where(x => x.RolPermiso.IdRol == idRol)
          .Select(x => x.IdUsuario)
          .Distinct()
          .ToListAsync();

    public async Task AgregarAsync(Rol rol) => await db.Roles.AddAsync(rol);

    public void Eliminar(Rol rol) => db.Roles.Remove(rol);

    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}
