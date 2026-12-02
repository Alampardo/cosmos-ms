using System.ComponentModel.DataAnnotations;
using Cosmos.Ventas.Services;

namespace Cosmos.Ventas.DTOs;

/// <summary>
/// Cliente (quien compra) con el resumen de sus compras. Compras cuenta todas sus ventas; TotalComprado
/// suma solo las confirmadas. PuedeEliminar es false si alguna reserva lo usa (la historia no se pierde).
/// </summary>
public record ClienteFichaDto(
    int IdCliente,
    string Documento,
    string Nombres,
    string Apellidos,
    string? Telefono,
    string? Email,
    DateOnly? FechaNacimiento,
    DateTime FechaRegistro,
    int Compras,
    decimal TotalComprado,
    DateTime? UltimaCompra,
    bool PuedeEliminar)
{
    /// <summary>Años cumplidos hoy; null si no se registró la fecha de nacimiento.</summary>
    public int? Edad => Edades.Hoy(FechaNacimiento);
}

/// <summary>Alta y edición desde la gestión de clientes (mismas reglas que el comprador de una reserva).</summary>
public class ClienteGuardarDto
{
    [Required, RegularExpression(@"^[A-Za-z0-9-]{4,20}$", ErrorMessage = "El documento debe tener entre 4 y 20 letras, números o guiones.")]
    public string Documento { get; set; } = null!;
    [Required, MaxLength(100)] public string Nombres { get; set; } = null!;
    [Required, MaxLength(100)] public string Apellidos { get; set; } = null!;
    [MaxLength(20)] public string? Telefono { get; set; }
    [EmailAddress, MaxLength(150)] public string? Email { get; set; }
    /// <summary>Opcional: no puede ser futura ni dar más de 120 años. Permite calcular la edad.</summary>
    public DateOnly? FechaNacimiento { get; set; }
}
