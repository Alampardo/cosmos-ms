namespace Cosmos.Catalogo.Models;

public class Ruta
{
    public int IdRuta { get; set; }
    public int IdCiudadOrigen { get; set; }
    public int IdCiudadDestino { get; set; }
    public decimal DistanciaKm { get; set; }
    public int TiempoEstimadoMin { get; set; }
    public bool Activo { get; set; } = true;

    public Ciudad CiudadOrigen { get; set; } = null!;
    public Ciudad CiudadDestino { get; set; } = null!;
    public ICollection<Horario> Horarios { get; set; } = new List<Horario>();
    public ICollection<Tarifa> Tarifas { get; set; } = new List<Tarifa>();
    /// <summary>Paradas de paso, informativas: no se vende hasta ellas.</summary>
    public List<RutaParada> Paradas { get; set; } = new();
}

public class RutaParada
{
    public int IdRutaParada { get; set; }
    public int IdRuta { get; set; }
    /// <summary>1, 2, 3… según minutos_desde_origen.</summary>
    public byte Orden { get; set; }
    public string Nombre { get; set; } = null!;
    public int MinutosDesdeOrigen { get; set; }
}

public class Horario
{
    public int IdHorario { get; set; }
    public int IdRuta { get; set; }
    public TimeOnly HoraSalida { get; set; }
    /// <summary>Si es menor que HoraSalida, el bus llega al día siguiente.</summary>
    public TimeOnly HoraLlegada { get; set; }
    public bool Lunes { get; set; }
    public bool Martes { get; set; }
    public bool Miercoles { get; set; }
    public bool Jueves { get; set; }
    public bool Viernes { get; set; }
    public bool Sabado { get; set; }
    public bool Domingo { get; set; }
    public bool Activo { get; set; } = true;

    public Ruta Ruta { get; set; } = null!;
}

public class TipoServicio
{
    public int IdTipoServicio { get; set; }
    public string Nombre { get; set; } = null!;
    public string? Descripcion { get; set; }
}

public class Tarifa
{
    public int IdTarifa { get; set; }
    public int IdRuta { get; set; }
    public int IdTipoServicio { get; set; }
    public decimal Precio { get; set; }
    public DateOnly VigenteDesde { get; set; }
    /// <summary>Null = sin fecha de fin.</summary>
    public DateOnly? VigenteHasta { get; set; }

    public Ruta Ruta { get; set; } = null!;
    public TipoServicio TipoServicio { get; set; } = null!;
}
