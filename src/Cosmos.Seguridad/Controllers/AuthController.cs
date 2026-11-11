using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Seguridad.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IAuthService auth, IUsuarioService usuarios) : ControllerBase
{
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
