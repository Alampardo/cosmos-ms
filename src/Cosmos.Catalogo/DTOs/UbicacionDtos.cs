using System.ComponentModel.DataAnnotations;

namespace Cosmos.Catalogo.DTOs;

public record DepartamentoDto(int IdDepartamento, string Nombre);

public class DepartamentoSaveDto
{
    [Required, MaxLength(50)] public string Nombre { get; set; } = null!;
}

public record CiudadDto(int IdCiudad, string Nombre, int IdDepartamento, string Departamento);

public class CiudadSaveDto
{
    [Required, Range(1, int.MaxValue)] public int IdDepartamento { get; set; }
    [Required, MaxLength(80)] public string Nombre { get; set; } = null!;
}

public record SucursalDto(int IdSucursal, string Nombre, int IdCiudad, string Ciudad, string Departamento, string? Direccion, bool Activo);

public class SucursalSaveDto
{
    /// <summary>Al editar debe ser el mismo: los usuarios y las ventas guardan el nombre.</summary>
    [Required, MinLength(3), MaxLength(80)] public string Nombre { get; set; } = null!;
    [Required, Range(1, int.MaxValue)] public int IdCiudad { get; set; }
    [MaxLength(150)] public string? Direccion { get; set; }
    public bool Activo { get; set; } = true;
}
