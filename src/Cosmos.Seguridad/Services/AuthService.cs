using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Exceptions;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;

namespace Cosmos.Seguridad.Services;

public class AuthService(
    IUsuarioRepository usuarios,
    IPasswordHasher hasher,
    ITokenService tokens) : IAuthService
{
    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto dto)
    {
        var usuario = await usuarios.ObtenerPorLoginAsync(dto.Usuario.Trim());

        // Mismo mensaje para "no existe" y "contraseña incorrecta": no revela qué usuarios existen.
        if (usuario is null || !hasher.Verificar(dto.Password, usuario.PasswordHash))
            throw new UnauthorizedException("Usuario o contraseña incorrectos.");

        if (!usuario.Activo)
            throw new UnauthorizedException("El usuario está desactivado.");

        usuario.UltimoAcceso = DateTime.Now;
        await usuarios.GuardarCambiosAsync();

        var (token, expira) = tokens.GenerarToken(usuario);
        return new LoginResponseDto(token, expira, usuario.ToDto());
    }
}
