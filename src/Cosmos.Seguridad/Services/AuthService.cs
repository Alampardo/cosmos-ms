using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Exceptions;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Cosmos.Seguridad.Services;

public class AuthService(
    IUsuarioRepository usuarios,
    IPasswordHasher hasher,
    ITokenService tokens,
    IOptions<BloqueoCuentaSettings> bloqueo,
    ILogger<AuthService> logger) : IAuthService
{
    private const string CredencialesInvalidas = "Usuario o contraseña incorrectos.";

    public async Task<LoginResponseDto> LoginAsync(LoginRequestDto dto)
    {
        var usuario = await usuarios.ObtenerPorLoginAsync(dto.Usuario.Trim());

        // Mismo mensaje para "no existe" y "contraseña incorrecta": no revela qué usuarios existen.
        if (usuario is null)
            throw new UnauthorizedException(CredencialesInvalidas);

        var ahora = DateTime.Now;
        if (usuario.Bloqueado(ahora))
            throw new CuentaBloqueadaException(MensajeBloqueo(usuario.BloqueadoHasta!.Value));

        if (!hasher.Verificar(dto.Password, usuario.PasswordHash))
        {
            // HU08: tras N fallos seguidos la cuenta queda bloqueada unos minutos (o hasta que la desbloquee un administrador).
            var config = bloqueo.Value;
            usuario.IntentosFallidos++;
            if (usuario.IntentosFallidos >= config.IntentosMaximos)
            {
                usuario.IntentosFallidos = 0;
                usuario.BloqueadoHasta = ahora.AddMinutes(config.MinutosBloqueo);
                await usuarios.GuardarCambiosAsync();
                logger.LogWarning("Cuenta {Username} bloqueada hasta {Hasta:HH:mm} por {N} intentos fallidos.",
                    usuario.Username, usuario.BloqueadoHasta, config.IntentosMaximos);
                throw new CuentaBloqueadaException(
                    $"{CredencialesInvalidas} Por {config.IntentosMaximos} intentos fallidos seguidos, la cuenta quedó bloqueada " +
                    $"por {config.MinutosBloqueo} minutos.");
            }
            await usuarios.GuardarCambiosAsync();
            throw new UnauthorizedException(CredencialesInvalidas);
        }

        if (!usuario.Activo)
            throw new UnauthorizedException("El usuario está desactivado.");

        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHasta = null;
        usuario.UltimoAcceso = ahora;
        await usuarios.GuardarCambiosAsync();

        var (token, expira) = tokens.GenerarToken(usuario);
        return new LoginResponseDto(token, expira, usuario.ToDto());
    }

    private static string MensajeBloqueo(DateTime hasta) =>
        $"La cuenta está bloqueada por intentos fallidos hasta las {hasta:HH:mm}. " +
        "Intente más tarde o pida a un administrador que la desbloquee.";
}
