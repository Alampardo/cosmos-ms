using Cosmos.Seguridad.Models;

namespace Cosmos.Seguridad.Repositories.Interfaces;

public interface IUsuarioRepository
{
    Task<List<Usuario>> ListarAsync();
    Task<Usuario?> ObtenerPorIdAsync(int id);
    Task<Usuario?> ObtenerPorLoginAsync(string usernameOEmail);
    Task<bool> ExisteAlgunoAsync();
    Task<bool> ExisteEmailAsync(string email, int? excluirId = null);
    Task<bool> ExisteUsernameAsync(string username, int? excluirId = null);
    Task<bool> ExisteCiAsync(string ci, int? excluirId = null);

    /// <summary>
    /// Sincroniza las filas de rol_permiso_usuario del usuario para que coincidan
    /// exactamente con <paramref name="idRolPermisos"/>. El usuario debe venir con
    /// sus RolPermisoUsuarios cargados (ObtenerPorIdAsync lo hace).
    /// Las filas que se mantienen conservan su estado (un permiso revocado sigue revocado);
    /// las nuevas entran como concedidas.
    /// </summary>
    void SincronizarAccesos(Usuario usuario, IEnumerable<int> idRolPermisos);

    Task AgregarAsync(Usuario usuario);
    Task GuardarCambiosAsync();
}
