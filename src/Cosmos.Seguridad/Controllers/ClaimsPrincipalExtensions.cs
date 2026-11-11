using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Cosmos.Seguridad.Exceptions;

namespace Cosmos.Seguridad.Controllers;

public static class ClaimsPrincipalExtensions
{
    public static int IdUsuario(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id)
            ? id
            : throw new UnauthorizedException("Token sin identificador de usuario.");
}
