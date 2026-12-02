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
    /// <summary>Pago acreditado (verificado con la pasarela).</summary>
    public const string PagoConfirmado = "pago.confirmado";
    public const string PagoRechazado = "pago.rechazado";

    // ---- Publica Ventas ----
    /// <summary>Compensación del SAGA: el pago se acreditó pero Ventas no pudo emitir los boletos.</summary>
    public const string VentaFallida = "venta.fallida";
    /// <summary>
    /// Se anularon boletos de una venta (de cualquier canal). Pagos devuelve el importe si la venta se
    /// cobró con QR (IdPago); Reportes descuenta los boletos.
    /// </summary>
    public const string BoletosAnulados = "venta.boletos-anulados";
    /// <summary>Se emitieron los boletos de una venta (ventanilla o QR). Lo consume Reportes.</summary>
    public const string BoletosEmitidos = "venta.boletos-emitidos";
    /// <summary>Se programó un viaje (capacidad para la ocupación). Lo consume Reportes.</summary>
    public const string ViajeProgramado = "viaje.programado";
    /// <summary>
    /// Un boleto se trasladó a otro viaje (mismo precio: no mueve dinero, por eso Pagos no lo consume).
    /// Lo consume Reportes (ocupación y reporte de anulados y reprogramados).
    /// </summary>
    public const string BoletoReprogramado = "venta.boleto-reprogramado";
}

public static class Colas
{
    /// <summary>Cola de Cosmos.Ventas: resultados de los cobros.</summary>
    public const string Ventas = "ventas.eventos-pagos";
    /// <summary>Cola de Cosmos.Pagos: ventas fallidas y anulaciones (devoluciones).</summary>
    public const string Pagos = "pagos.eventos-ventas";
    /// <summary>
    /// Cola de Cosmos.Reportes (modelo de lectura CQRS). Se declara aunque Reportes no esté corriendo
    /// (perfil opcional): los eventos esperan en ella y, al activarlo, reconstruye su historia completa.
    /// </summary>
    public const string Reportes = "reportes.eventos";
    /// <summary>
    /// Cola de Cosmos.Notificaciones (correos al comprador). Perfil opcional "correo": igual que la de
    /// Reportes, se declara siempre y los eventos esperan en ella hasta que el servicio arranque.
    /// </summary>
    public const string Notificaciones = "notificaciones.eventos";

    /// <summary>Cola -> claves de enrutamiento enlazadas. Todos los servicios declaran la topología completa,
    /// así ningún evento se pierde por publicarse antes de que el servicio que lo consume haya arrancado.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Enlaces = new Dictionary<string, string[]>
    {
        [Ventas] = [Eventos.PagoConfirmado, Eventos.PagoRechazado],
        [Pagos] = [Eventos.VentaFallida, Eventos.BoletosAnulados],
        [Reportes] = [Eventos.ViajeProgramado, Eventos.BoletosEmitidos, Eventos.BoletosAnulados, Eventos.PagoConfirmado,
                      Eventos.BoletoReprogramado],
        [Notificaciones] = [Eventos.BoletosEmitidos, Eventos.BoletosAnulados, Eventos.PagoConfirmado]
    };

    public static string Muertos(string cola) => cola + ".dlq";
}

// ---------------------------------------------------------------- contratos (datos de cada evento)

/// <param name="ClienteEmail">Correo del comprador (lo usa Notificaciones); null si no lo dio.</param>
public record PagoConfirmadoEvento(
    int IdReserva, int IdPago, decimal Monto, string Moneda, DateTime FechaPago, string Pasarela, string? IdTransaccion,
    string? ClienteEmail = null, string? ClienteNombre = null);

public record PagoRechazadoEvento(int IdReserva, int IdPago, string Motivo);

public record VentaFallidaEvento(int IdReserva, int IdPago, decimal Monto, string Motivo);

public record BoletoAnuladoInfo(int IdBoleto, string Codigo, short NumeroAsiento, decimal Precio);

/// <param name="IdPago">Pago de Cosmos.Pagos que cobró la venta; null si se cobró en efectivo (ventanilla).</param>
public record BoletosAnuladosEvento(
    int IdVenta, int IdReserva, int? IdPago, IReadOnlyList<BoletoAnuladoInfo> Boletos, decimal MontoDevolver, string AnuladoPor,
    string? Motivo = null, DateTime? FechaAnulacion = null,
    string? ClienteEmail = null, string? ClienteNombre = null, ViajeInfo? Viaje = null);

/// <summary>Datos del viaje, copiados en los eventos de venta para que el lector no tenga que consultarlos.</summary>
public record ViajeInfo(int IdViaje, int IdRuta, string Origen, string Destino, DateTime FechaHoraSalida, string TipoServicio, string BusNumeroInterno);

public record ViajeProgramadoEvento(ViajeInfo Viaje, int TotalAsientos, DateTime FechaProgramacion);

public record BoletoEmitidoInfo(int IdBoleto, string Codigo, short NumeroAsiento, decimal Precio);

/// <param name="Canal">VENTANILLA (efectivo, confirmación directa) o EN_LINEA (QR, Cosmos.Pagos).</param>
/// <param name="Sucursal">Sucursal del usuario que hizo la reserva; null en las compras en línea.</param>
public record BoletosEmitidosEvento(
    int IdVenta, int IdReserva, DateTime FechaVenta, string Canal, int? IdPago,
    int IdUsuarioVendedor, string UsernameVendedor, string? Sucursal,
    string ClienteDocumento, string ClienteNombre,
    ViajeInfo Viaje, IReadOnlyList<BoletoEmitidoInfo> Boletos, decimal Total,
    string? ClienteEmail = null);

/// <summary>
/// El boleto IdBoletoOrigen pasó a REPROGRAMADO y se emitió IdBoletoNuevo (misma venta, pasajero y precio)
/// en el asiento NumeroAsiento del viaje Viaje.
/// </summary>
public record BoletoReprogramadoEvento(
    int IdVenta, int IdBoletoOrigen, string CodigoOrigen, int IdBoletoNuevo, string CodigoNuevo,
    short NumeroAsiento, ViajeInfo Viaje, string ReprogramadoPor, string Motivo, DateTime FechaReprogramacion);

public static class Canales
{
    public const string Ventanilla = "VENTANILLA";
    public const string EnLinea = "EN_LINEA";
}
