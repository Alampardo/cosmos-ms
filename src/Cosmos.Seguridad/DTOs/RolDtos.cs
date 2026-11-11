using System.ComponentModel.DataAnnotations;

namespace Cosmos.Seguridad.DTOs;

public record RolDto(
    int IdRol,
    string Nombre,
    string? Descripcion,
    bool Activo,
    IReadOnlyList<PermisoDto> Permisos);

public class RolCreateDto
{
    [Required, MaxLength(50)] public string Nombre { get; set; } = null!;
    [MaxLength(255)] public string? Descripcion { get; set; }
    public List<int> IdPermisos { get; set; } = new();
}

public class RolUpdateDto
{
    [Required, MaxLength(50)] public string Nombre { get; set; } = null!;
    [MaxLength(255)] public string? Descripcion { get; set; }
    public bool Activo { get; set; } = true;
}

public class AsignarPermisosDto
{
    [Required] public List<int> IdPermisos { get; set; } = new();
}
