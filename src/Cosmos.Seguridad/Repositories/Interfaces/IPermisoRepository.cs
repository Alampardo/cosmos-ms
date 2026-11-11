using Cosmos.Seguridad.Models;

namespace Cosmos.Seguridad.Repositories.Interfaces;

public interface IPermisoRepository
{
    Task<List<Permiso>> ListarAsync();
    Task<Permiso?> ObtenerPorIdAsync(int id);
    Task<List<Permiso>> ObtenerPorIdsAsync(IEnumerable<int> ids);
    Task<bool> ExisteCodigoAsync(string codigo, int? excluirId = null);

    /// <summary>True si el permiso forma parte de algún rol.</summary>
    Task<bool> EnUsoAsync(int idPermiso);

    Task AgregarAsync(Permiso permiso);
    void Eliminar(Permiso permiso);
    Task GuardarCambiosAsync();
}
