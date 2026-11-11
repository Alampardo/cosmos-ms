namespace Cosmos.Catalogo.Models;

public class Departamento
{
    public int IdDepartamento { get; set; }
    public string Nombre { get; set; } = null!;

    public ICollection<Ciudad> Ciudades { get; set; } = new List<Ciudad>();
}

public class Ciudad
{
    public int IdCiudad { get; set; }
    public int IdDepartamento { get; set; }
    public string Nombre { get; set; } = null!;

    public Departamento Departamento { get; set; } = null!;
}
