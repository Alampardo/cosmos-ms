using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Models;

namespace Cosmos.Seguridad.Services.Interfaces;

public interface IAuthService
{
    Task<LoginResponseDto> LoginAsync(LoginRequestDto dto);
}

public interface ITokenService
{
    (string Token, DateTime Expira) GenerarToken(Usuario usuario);
    /// <summary>Token de invitado: id negativo aleatorio, rol INVITADO, solo reservar y pagar.</summary>
    (string Token, DateTime Expira) GenerarTokenInvitado();
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verificar(string password, string hash);
}

public interface IUsuarioService
{
    Task<List<UsuarioDto>> ListarAsync();
    Task<UsuarioDto> ObtenerAsync(int id);
    Task<UsuarioDto> CrearAsync(UsuarioCreateDto dto);
    Task<UsuarioDto> ActualizarAsync(int id, UsuarioUpdateDto dto, int idUsuarioActual);
    Task CambiarPasswordAsync(int id, CambiarPasswordDto dto);
    Task<UsuarioDto> AsignarRolesAsync(int id, AsignarRolesDto dto);
    Task<List<AccesoUsuarioDto>> ListarAccesosAsync(int id);
    /// <summary>Revoca (concedido = false) o vuelve a conceder un permiso de un rol solo a este usuario.</summary>
    Task<List<AccesoUsuarioDto>> CambiarAccesoAsync(int id, AccesoRefDto dto, bool conceder, int idUsuarioActual);
    /// <summary>Baja lógica (activo = 0).</summary>
    Task DesactivarAsync(int id, int idUsuarioActual);
    Task<UsuarioDto> DesbloquearAsync(int id);
}

public interface IRolService
{
    Task<List<RolDto>> ListarAsync();
    Task<RolDto> ObtenerAsync(int id);
    Task<RolDto> CrearAsync(RolCreateDto dto);
    Task<RolDto> ActualizarAsync(int id, RolUpdateDto dto);
    Task<RolDto> AsignarPermisosAsync(int id, AsignarPermisosDto dto);
    Task EliminarAsync(int id);
}

public interface IPermisoService
{
    Task<List<PermisoDto>> ListarAsync();
    Task<PermisoDto> ObtenerAsync(int id);
    Task<PermisoDto> CrearAsync(PermisoSaveDto dto);
    Task<PermisoDto> ActualizarAsync(int id, PermisoSaveDto dto);
    Task EliminarAsync(int id);
}
