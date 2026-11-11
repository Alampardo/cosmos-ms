using System.ComponentModel.DataAnnotations;

namespace Cosmos.Seguridad.DTOs;

public record PermisoDto(int IdPermiso, string Codigo, string Nombre, string? Descripcion);

public class PermisoSaveDto
{
    [Required, MaxLength(80), RegularExpression("^[A-Z0-9_]+$",
        ErrorMessage = "El código solo admite mayúsculas, números y guion bajo (ej. VENTAS_CREAR).")]
    public string Codigo { get; set; } = null!;

    [Required, MaxLength(100)] public string Nombre { get; set; } = null!;
    [MaxLength(255)] public string? Descripcion { get; set; }
}
