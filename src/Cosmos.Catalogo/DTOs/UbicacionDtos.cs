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
