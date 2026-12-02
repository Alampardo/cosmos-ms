using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Security.Claims;
using System.Text;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Cosmos.Seguridad.Services;

public class TokenService(IOptions<JwtSettings> options) : ITokenService
{
    private readonly JwtSettings _cfg = options.Value;

    public (string Token, DateTime Expira) GenerarToken(Usuario usuario)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.IdUsuario.ToString()),
            new(JwtRegisteredClaimNames.Email, usuario.Email),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(CosmosClaims.Username, usuario.Username),
            new(CosmosClaims.Nombre, $"{usuario.Nombre} {usuario.Apellido}"),
        };
        if (!string.IsNullOrWhiteSpace(usuario.Sucursal)) claims.Add(new Claim(CosmosClaims.Sucursal, usuario.Sucursal));
        claims.AddRange(usuario.RolesActivos().Select(r => new Claim(CosmosClaims.Rol, r)));
        claims.AddRange(usuario.PermisosActivos().Select(p => new Claim(CosmosClaims.Permiso, p)));

        return Firmar(claims, _cfg.ExpiraMinutos);
    }

    public (string Token, DateTime Expira) GenerarTokenInvitado()
    {
        var id = -RandomNumberGenerator.GetInt32(1, int.MaxValue);
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(CosmosClaims.Username, $"invitado{-id}"),
            new(CosmosClaims.Nombre, "Invitado"),
            new(CosmosClaims.Rol, Invitado.Rol),
        };
        claims.AddRange(Invitado.Permisos.Select(p => new Claim(CosmosClaims.Permiso, p)));
        return Firmar(claims, _cfg.InvitadoMinutos);
    }

    private (string Token, DateTime Expira) Firmar(List<Claim> claims, int minutos)
    {
        var expira = DateTime.UtcNow.AddMinutes(minutos);
        var credenciales = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_cfg.Key)), SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _cfg.Issuer,
            audience: _cfg.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: expira,
            signingCredentials: credenciales);

        return (new JwtSecurityTokenHandler().WriteToken(token), expira);
    }
}
