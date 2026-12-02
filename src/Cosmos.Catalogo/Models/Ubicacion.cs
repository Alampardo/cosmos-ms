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

/// <summary>
/// Terminal u oficina donde se vende en ventanilla. El usuario de Seguridad guarda su NOMBRE (viaja en el
/// JWT y Ventas lo copia en cada venta), así que el nombre no cambia y la sucursal no se borra: se desactiva.
/// </summary>
public class Sucursal
{
    public int IdSucursal { get; set; }
    public string Nombre { get; set; } = null!;
    public int IdCiudad { get; set; }
    public string? Direccion { get; set; }
    public bool Activo { get; set; } = true;

    public Ciudad Ciudad { get; set; } = null!;
}
