using Cosmos.Mensajeria;
using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Models;

namespace Cosmos.Pagos.Services.Interfaces;

public interface IPagoService
{
    /// <summary>
    /// Pide el cobro de una reserva: consulta a Ventas el monto y el estado (con el JWT del usuario),
    /// registra el pago y genera el cobro en la pasarela. Si la reserva ya tiene un cobro pendiente,
    /// devuelve ese mismo (no genera dos QR para la misma reserva).
    /// </summary>
    Task<(PagoDto Pago, bool Creado)> CrearAsync(CrearPagoDto dto, UsuarioActual usuario);

    /// <summary>
    /// Estado del pago para la consulta periódica del frontend. Si todavía espera a la pasarela, antes
    /// de responder le pregunta el estado real (por si el aviso no llegó).
    /// </summary>
    Task<PagoDto> ObtenerAsync(int id, UsuarioActual usuario);

    Task<List<PagoDto>> ListarAsync(int? idReserva, EstadoPago? estado, UsuarioActual usuario);
}

public interface IAcreditacionService
{
    /// <summary>
    /// Verifica con la pasarela el estado real de la transacción y aplica el resultado (una sola vez):
    /// pagada por el monto correcto -> CONFIRMADO + pago.confirmado; rechazada o monto distinto ->
    /// RECHAZADO + pago.rechazado; pendiente y vencida -> VENCIDO.
    /// </summary>
    Task<Pago> VerificarAsync(int idPago, string origen);

    /// <summary>
    /// Aviso (callback) de la pasarela. No se confía en el contenido: solo identifica el pago y
    /// dispara <see cref="VerificarAsync"/>.
    /// </summary>
    /// <summary>
    /// Aviso (callback) de la pasarela. Nunca acredita por sí mismo: si es válido dispara la verificación
    /// contra la pasarela; si no (identificador desconocido, transacción que no coincide), se registra en el
    /// log y se descarta.
    /// </summary>
    Task<AvisoRecibidoDto> ProcesarAvisoAsync(string? identificador, string? idTransaccion, string? remitente = null);
}

public interface IDevolucionService
{
    /// <summary>venta.fallida: devuelve TODO lo acreditado del pago (idempotente por pago).</summary>
    Task<DevolucionDto?> RegistrarPorVentaFallidaAsync(VentaFallidaEvento e, string idEvento);

    /// <summary>venta.boletos-anulados: devuelve el importe de esos boletos (idempotente por boletos).</summary>
    Task<DevolucionDto?> RegistrarPorAnulacionAsync(BoletosAnuladosEvento e, string idEvento);

    Task<List<DevolucionDto>> ListarAsync(EstadoDevolucion? estado, int? idPago);
    Task<DevolucionDto> ObtenerAsync(int id);
    /// <summary>Marca la devolución como PROCESADA (el dinero ya se reintegró por la pasarela o en caja).</summary>
    Task<DevolucionDto> ProcesarAsync(int id, UsuarioActual usuario);
}
