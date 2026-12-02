using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Cosmos.Seguridad.Services;

namespace Cosmos.Seguridad.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth, IUsuarioService usuarios, ITokenService tokens) : ControllerBase
{
    /// <summary>
    /// Compra sin cuenta: token corto de invitado (solo reservar y pagar con QR). Público, con límite
    /// de pedidos por IP (429 si se supera).
    /// </summary>
    [HttpPost("invitado")]
    [AllowAnonymous, EnableRateLimiting(Invitado.Limite)]
    public ActionResult<InvitadoResponseDto> EntrarComoInvitado()
    {
        var (token, expira) = tokens.GenerarTokenInvitado();
        return Ok(new InvitadoResponseDto(token, expira));
    }

    /// <summary>Autentica con username o email y devuelve un JWT.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<LoginResponseDto>> Login(LoginRequestDto dto) =>
        Ok(await auth.LoginAsync(dto));

    /// <summary>Datos del usuario dueño del token.</summary>
    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UsuarioDto>> Me() =>
        Ok(await usuarios.ObtenerAsync(User.IdUsuario()));
}
