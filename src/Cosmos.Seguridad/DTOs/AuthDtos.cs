using System.ComponentModel.DataAnnotations;

namespace Cosmos.Seguridad.DTOs;

public class LoginRequestDto
{
    /// <summary>Username o email.</summary>
    [Required, MaxLength(150)]
    public string Usuario { get; set; } = null!;

    [Required, MaxLength(100)]
    public string Password { get; set; } = null!;
}

public record LoginResponseDto(
    string Token,
    DateTime Expira,
    UsuarioDto Usuario);
