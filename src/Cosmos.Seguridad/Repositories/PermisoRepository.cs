using Cosmos.Seguridad.Data;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Seguridad.Repositories;

public class PermisoRepository(SeguridadDbContext db) : IPermisoRepository
{
    public Task<List<Permiso>> ListarAsync() =>
        db.Permisos.AsNoTracking().OrderBy(p => p.IdPermiso).ToListAsync();

    public Task<Permiso?> ObtenerPorIdAsync(int id) =>
        db.Permisos.FirstOrDefaultAsync(p => p.IdPermiso == id);

    public Task<List<Permiso>> ObtenerPorIdsAsync(IEnumerable<int> ids)
    {
        var lista = ids.Distinct().ToList();
        return db.Permisos.Where(p => lista.Contains(p.IdPermiso)).ToListAsync();
    }

    public Task<bool> ExisteCodigoAsync(string codigo, int? excluirId = null) =>
        db.Permisos.AnyAsync(p => p.Codigo == codigo && p.IdPermiso != excluirId);

    public Task<bool> EnUsoAsync(int idPermiso) =>
        db.RolPermisos.AnyAsync(rp => rp.IdPermiso == idPermiso);

    public async Task AgregarAsync(Permiso permiso) => await db.Permisos.AddAsync(permiso);

    public void Eliminar(Permiso permiso) => db.Permisos.Remove(permiso);

    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}
