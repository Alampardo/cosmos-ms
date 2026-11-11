namespace Cosmos.Ventas.Models;

public enum EstadoViaje { PROGRAMADO, EN_CURSO, FINALIZADO, CANCELADO }
public enum EstadoAsiento { LIBRE, RESERVADO, VENDIDO }

/// <summary>Una salida concreta. Los Id* de Catálogo no tienen FK; el resto es una copia.</summary>
public class Viaje
{
    public int IdViaje { get; set; }

    public int IdHorario { get; set; }
    public int IdBus { get; set; }
    public int IdRuta { get; set; }
    public int IdCiudadOrigen { get; set; }
    public int IdCiudadDestino { get; set; }
    public int IdTipoServicio { get; set; }

    public string Origen { get; set; } = null!;
    public string Destino { get; set; } = null!;
    public string TipoServicio { get; set; } = null!;
    public string BusNumeroInterno { get; set; } = null!;
    public string BusPlaca { get; set; } = null!;

    public DateOnly FechaSalida { get; set; }
    public DateTime FechaHoraSalida { get; set; }
    public DateTime FechaHoraLlegada { get; set; }
    public EstadoViaje Estado { get; set; } = EstadoViaje.PROGRAMADO;
    public int IdUsuarioProgramo { get; set; }
    public DateTime FechaCreacion { get; set; } = DateTime.Now;

    public ICollection<ViajeAsiento> Asientos { get; set; } = new List<ViajeAsiento>();
}

public class ViajeAsiento
{
    public int IdViajeAsiento { get; set; }
    public int IdViaje { get; set; }
    public short Numero { get; set; }
    public byte Piso { get; set; }
    public byte Fila { get; set; }
    public byte Columna { get; set; }
    public string Ubicacion { get; set; } = null!;
    public EstadoAsiento Estado { get; set; } = EstadoAsiento.LIBRE;
    /// <summary>Reserva que lo bloquea (RESERVADO) o que lo compró (VENDIDO).</summary>
    public int? IdReserva { get; set; }

    public Viaje Viaje { get; set; } = null!;
    public Reserva? Reserva { get; set; }
}
