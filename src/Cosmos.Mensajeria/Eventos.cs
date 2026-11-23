namespace Cosmos.Mensajeria;

/// <summary>
/// Nombres compartidos del bus de eventos (RabbitMQ). Exchange topic "cosmos.eventos": la clave de
/// enrutamiento es el tipo del evento. Cada servicio consume de SU cola durable, enlazada solo a los
/// eventos que le interesan.
/// </summary>
public static class Eventos
{
    public const string Exchange = "cosmos.eventos";
    /// <summary>Exchange de mensajes muertos: recibe lo que un consumidor no pudo procesar tras reintentar.</summary>
    public const string ExchangeMuertos = "cosmos.eventos.dlx";

    // ---- Publica Pagos ----
    public const string PagoConfirmado = "pago.confirmado";
    public const string PagoRechazado = "pago.rechazado";

    // ---- Publica Ventas ----
    /// <summary>Compensación del SAGA: el pago se acreditó pero Ventas no pudo emitir los boletos.</summary>
    public const string VentaFallida = "venta.fallida";
    /// <summary>Se anularon boletos de una venta pagada por Pagos: hay que devolver su importe.</summary>
    public const string BoletosAnulados = "venta.boletos-anulados";
}

public static class Colas
{
    /// <summary>Cola de Cosmos.Ventas: resultados de los cobros.</summary>
    public const string Ventas = "ventas.eventos-pagos";
    /// <summary>Cola de Cosmos.Pagos: ventas fallidas y anulaciones (devoluciones).</summary>
    public const string Pagos = "pagos.eventos-ventas";

    /// <summary>Cola -> claves de enrutamiento enlazadas. Ambos servicios declaran la topología completa,
    /// así ningún evento se pierde por publicarse antes de que el otro servicio haya arrancado.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Enlaces = new Dictionary<string, string[]>
    {
        [Ventas] = [Eventos.PagoConfirmado, Eventos.PagoRechazado],
        [Pagos] = [Eventos.VentaFallida, Eventos.BoletosAnulados]
    };

    public static string Muertos(string cola) => cola + ".dlq";
}

// ---------------------------------------------------------------- contratos (datos de cada evento)

public record PagoConfirmadoEvento(
    int IdReserva, int IdPago, decimal Monto, string Moneda, DateTime FechaPago, string Pasarela, string? IdTransaccion);

public record PagoRechazadoEvento(int IdReserva, int IdPago, string Motivo);

public record VentaFallidaEvento(int IdReserva, int IdPago, decimal Monto, string Motivo);

public record BoletoAnuladoInfo(int IdBoleto, string Codigo, short NumeroAsiento, decimal Precio);

public record BoletosAnuladosEvento(
    int IdVenta, int IdReserva, int IdPago, IReadOnlyList<BoletoAnuladoInfo> Boletos, decimal MontoDevolver, string AnuladoPor,
    string? Motivo = null);
