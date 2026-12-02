namespace Cosmos.Pagos.Models;

public enum EstadoPago { PENDIENTE, CONFIRMADO, RECHAZADO, VENCIDO, DEVUELTO, ERROR }
public enum MotivoDevolucion { VENTA_FALLIDA, BOLETOS_ANULADOS, MONTO_INCORRECTO }
public enum EstadoDevolucion { PENDIENTE, PROCESADA }

/// <summary>Un cobro pedido a la pasarela para una reserva de Cosmos.Ventas.</summary>
public class Pago
{
    public int IdPago { get; set; }
    public int IdReserva { get; set; }
    public int IdUsuario { get; set; }
    public string Username { get; set; } = null!;
    /// <summary>Copiado de Ventas al pedir el cobro. Nunca viene del cliente.</summary>
    public decimal Monto { get; set; }
    public string Moneda { get; set; } = "BOB";
    public string Pasarela { get; set; } = null!;
    /// <summary>Referencia única que se envía a la pasarela ("identificador" en Libélula).</summary>
    public string Identificador { get; set; } = null!;
    public string? IdTransaccion { get; set; }
    public string? CodigoRecaudacion { get; set; }
    public string? UrlPasarela { get; set; }
    public string? Qr { get; set; }
    public EstadoPago Estado { get; set; } = EstadoPago.PENDIENTE;
    public string? Motivo { get; set; }
    /// <summary>Importe que la pasarela informó como pagado al verificar la transacción.</summary>
    public decimal? MontoAcreditado { get; set; }
    public DateTime FechaCreacion { get; set; }
    /// <summary>Expiración de la reserva: después de esta hora Ventas ya no emite boletos.</summary>
    public DateTime FechaExpiracion { get; set; }
    public DateTime? FechaAcreditacion { get; set; }
    /// <summary>Contacto del comprador (de la reserva, o el correo del usuario), para el aviso de pago acreditado.</summary>
    public string? EmailCliente { get; set; }
    public string? NombreCliente { get; set; }

    public ICollection<Devolucion> Devoluciones { get; set; } = new List<Devolucion>();

    /// <summary>Estados en los que todavía puede llegar un aviso de la pasarela.</summary>
    public bool EsperaPasarela => Estado is EstadoPago.PENDIENTE or EstadoPago.VENCIDO;
}

/// <summary>Dinero a reintegrar al cliente: la transacción compensatoria del SAGA.</summary>
public class Devolucion
{
    public int IdDevolucion { get; set; }
    public int IdPago { get; set; }
    public decimal Monto { get; set; }
    public MotivoDevolucion Motivo { get; set; }
    public string? Detalle { get; set; }
    /// <summary>Clave de idempotencia: un mismo hecho no genera dos devoluciones.</summary>
    public string Clave { get; set; } = null!;
    public string? IdEvento { get; set; }
    public EstadoDevolucion Estado { get; set; } = EstadoDevolucion.PENDIENTE;
    public DateTime FechaRegistro { get; set; }
    public DateTime? FechaProceso { get; set; }
    public int? IdUsuarioProceso { get; set; }

    public Pago Pago { get; set; } = null!;
}

/// <summary>Registro propio de la pasarela SIMULADA (lo que guardaría la pasarela externa de su lado).</summary>
public class TransaccionSimulada
{
    public string IdTransaccion { get; set; } = null!;
    public string Identificador { get; set; } = null!;
    public string Descripcion { get; set; } = null!;
    public decimal Monto { get; set; }
    public string Moneda { get; set; } = "BOB";
    public string CallbackUrl { get; set; } = null!;
    public string? UrlRetorno { get; set; }
    public string Estado { get; set; } = EstadoSimulada.Pendiente;
    public decimal? MontoPagado { get; set; }
    public DateTime FechaCreacion { get; set; }
    public DateTime? FechaResolucion { get; set; }
}

public static class EstadoSimulada
{
    public const string Pendiente = "PENDIENTE";
    public const string Pagada = "PAGADA";
    public const string Rechazada = "RECHAZADA";
}
