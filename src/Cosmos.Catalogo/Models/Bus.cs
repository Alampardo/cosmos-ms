namespace Cosmos.Catalogo.Models;

public class Bus
{
    public int IdBus { get; set; }
    public string NumeroInterno { get; set; } = null!;
    public string Placa { get; set; } = null!;
    public string Marca { get; set; } = null!;
    public string Modelo { get; set; } = null!;
    public short Anio { get; set; }
    /// <summary>Un solo tipo por bus: todos sus asientos son de este tipo.</summary>
    public int IdTipoServicio { get; set; }
    public bool Activo { get; set; } = true;

    public TipoServicio TipoServicio { get; set; } = null!;
    public PlanoAsientos? Plano { get; set; }
}

public class PlanoAsientos
{
    public int IdPlanoAsientos { get; set; }
    public int IdBus { get; set; }
    public string? Descripcion { get; set; }
    public byte CantidadPisos { get; set; } = 1;

    public Bus Bus { get; set; } = null!;
    public ICollection<Asiento> Asientos { get; set; } = new List<Asiento>();
}

public enum UbicacionAsiento { VENTANA, PASILLO }

public class Asiento
{
    public int IdAsiento { get; set; }
    public int IdPlanoAsientos { get; set; }
    public short Numero { get; set; }
    public byte Piso { get; set; }
    public byte Fila { get; set; }
    public byte Columna { get; set; }
    public UbicacionAsiento Ubicacion { get; set; }

    public PlanoAsientos Plano { get; set; } = null!;
}
