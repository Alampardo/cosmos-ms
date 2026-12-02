namespace Cosmos.Ventas.Models;

public enum EstadoReserva { PENDIENTE, CONFIRMADA, EXPIRADA, CANCELADA }
public enum EstadoVenta { CONFIRMADA, ANULADA }
/// <summary>REPROGRAMADO: se trasladó a otro viaje; el boleto vigente es el que lo tiene como IdBoletoOrigen.</summary>
public enum EstadoBoleto { VIGENTE, ANULADO, REPROGRAMADO }
public enum OrigenConfirmacion { DIRECTA, PAGOS }

/// <summary>Quien compra.</summary>
public class Cliente
{
    public int IdCliente { get; set; }
    public string Documento { get; set; } = null!;
    public string Nombres { get; set; } = null!;
    public string Apellidos { get; set; } = null!;
    public string? Telefono { get; set; }
    public string? Email { get; set; }
    /// <summary>Opcional. La edad no se guarda: se calcula al consultar (ver Edades).</summary>
    public DateOnly? FechaNacimiento { get; set; }
    public DateTime FechaRegistro { get; set; } = DateTime.Now;
}

/// <summary>Quien viaja (puede no ser el cliente).</summary>
public class Pasajero
{
    public int IdPasajero { get; set; }
    public string Documento { get; set; } = null!;
    public string Nombres { get; set; } = null!;
    public string Apellidos { get; set; } = null!;
    public DateOnly? FechaNacimiento { get; set; }
    public string? Telefono { get; set; }
}

public class Reserva
{
    public int IdReserva { get; set; }
    public int IdViaje { get; set; }
    public int IdCliente { get; set; }
    public int IdUsuario { get; set; }
    public string Username { get; set; } = null!;
    /// <summary>Sucursal del usuario que reservó (claim "sucursal" del JWT). Null en compras en línea.</summary>
    public string? Sucursal { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime ExpiraEn { get; set; }
    public decimal Total { get; set; }
    public EstadoReserva Estado { get; set; } = EstadoReserva.PENDIENTE;

    public Viaje Viaje { get; set; } = null!;
    public Cliente Cliente { get; set; } = null!;
    public ICollection<ReservaAsiento> Detalle { get; set; } = new List<ReservaAsiento>();

    public bool Vencida(DateTime ahora) => Estado == EstadoReserva.PENDIENTE && ExpiraEn <= ahora;
}

public class ReservaAsiento
{
    public int IdReservaAsiento { get; set; }
    public int IdReserva { get; set; }
    public int IdViajeAsiento { get; set; }
    public short NumeroAsiento { get; set; }
    public int IdPasajero { get; set; }
    public decimal Precio { get; set; }
    public int IdTarifa { get; set; }

    public Reserva Reserva { get; set; } = null!;
    public Pasajero Pasajero { get; set; } = null!;
}

public class Venta
{
    public int IdVenta { get; set; }
    public int IdReserva { get; set; }
    public int IdViaje { get; set; }
    public int IdCliente { get; set; }
    public int IdUsuarioVendedor { get; set; }
    public string UsernameVendedor { get; set; } = null!;
    public string? Sucursal { get; set; }
    public DateTime Fecha { get; set; }
    public decimal Total { get; set; }
    public OrigenConfirmacion OrigenConfirmacion { get; set; }
    /// <summary>Pago (Cosmos.Pagos) que originó la venta. NULL en la venta directa de ventanilla.</summary>
    public int? IdPago { get; set; }
    public EstadoVenta Estado { get; set; } = EstadoVenta.CONFIRMADA;

    public Viaje Viaje { get; set; } = null!;
    public Cliente Cliente { get; set; } = null!;
    public ICollection<Boleto> Boletos { get; set; } = new List<Boleto>();
}

public class Boleto
{
    public int IdBoleto { get; set; }
    public string Codigo { get; set; } = null!;
    public int IdVenta { get; set; }
    public int IdViaje { get; set; }
    public int IdViajeAsiento { get; set; }
    public short NumeroAsiento { get; set; }
    public int IdPasajero { get; set; }
    /// <summary>Precio copiado de la tarifa al reservar; no cambia si después cambia la tarifa.</summary>
    public decimal Precio { get; set; }
    public int IdTarifa { get; set; }
    public EstadoBoleto Estado { get; set; } = EstadoBoleto.VIGENTE;
    public DateTime? FechaAnulacion { get; set; }
    public int? IdUsuarioAnulo { get; set; }
    public string? MotivoAnulacion { get; set; }
    public DateTime? FechaReprogramacion { get; set; }
    public int? IdUsuarioReprogramo { get; set; }
    public string? MotivoReprogramacion { get; set; }
    /// <summary>Boleto del que proviene este por una reprogramación; null en los emitidos por una venta.</summary>
    public int? IdBoletoOrigen { get; set; }

    public Venta Venta { get; set; } = null!;
    public Pasajero Pasajero { get; set; } = null!;
    public ViajeAsiento ViajeAsiento { get; set; } = null!;
}
