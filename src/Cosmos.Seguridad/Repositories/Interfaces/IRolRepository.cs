using Cosmos.Seguridad.Models;

namespace Cosmos.Seguridad.Repositories.Interfaces;

public interface IRolRepository
{
    Task<List<Rol>> ListarAsync();
    Task<Rol?> ObtenerPorIdAsync(int id);
    Task<Rol?> ObtenerPorNombreAsync(string nombre);
    Task<List<Rol>> ObtenerPorIdsAsync(IEnumerable<int> ids);
    Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null);

    /// <summary>Ids de los usuarios que tienen asignado el rol.</summary>
    Task<List<int>> ObtenerIdUsuariosConRolAsync(int idRol);

    Task AgregarAsync(Rol rol);
    void Eliminar(Rol rol);
    Task GuardarCambiosAsync();
}
