using Cosmos.Mensajeria;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;

namespace Cosmos.Ventas.Services.Interfaces;

public interface IViajeService
{
    /// <summary>Programa el viaje y copia el plano del bus desde Catálogo a viaje_asiento.</summary>
    Task<ViajeDto> ProgramarAsync(ProgramarViajeDto dto, UsuarioActual usuario);
    Task<List<ViajeDto>> BuscarAsync(int? idOrigen, int? idDestino, DateOnly? fecha);
    Task<ViajeDto> ObtenerAsync(int id);
    /// <summary>Plano del viaje con el estado de cada asiento (libera antes las reservas vencidas).</summary>
    Task<PlanoViajeDto> ObtenerPlanoAsync(int id);
}

public interface IReservaService
{
    /// <summary>Paso 1: bloquea los asientos y cotiza el precio con la tarifa vigente.</summary>
    Task<ReservaDto> CrearAsync(CrearReservaDto dto, UsuarioActual usuario);
    Task<ReservaDto> ObtenerAsync(int id, UsuarioActual usuario);
    Task CancelarAsync(int id, UsuarioActual usuario);
    /// <summary>Marca EXPIRADAS las reservas vencidas y libera sus asientos. Devuelve cuántas.</summary>
    Task<int> LiberarVencidasAsync(int? idViaje = null);
    /// <summary>
    /// Evento pago.rechazado: cancela la reserva PENDIENTE y libera sus asientos. Idempotente: si la
    /// reserva ya no está pendiente (expirada, cancelada) no hace nada. Devuelve si la canceló.
    /// </summary>
    Task<bool> CancelarPorPagoRechazadoAsync(int idReserva, int idPago, string motivo);
}

/// <summary>Resultado de procesar pago.confirmado: la venta emitida, o el motivo por el que no se pudo.</summary>
public record ResultadoConfirmacionPago(VentaDto? Venta, string? MotivoFallo)
{
    public bool Emitida => Venta is not null;
}

/// <summary>
/// Paso 2, independiente de la reserva y de HTTP. Idempotente: confirmar dos veces la misma
/// reserva (o recibir dos veces el mismo pago.confirmado) devuelve la misma venta, sin duplicar boletos.
/// </summary>
public interface IConfirmacionVentaService
{
    /// <summary>Venta directa (ventanilla). Lanza 404/409 si no se puede confirmar.</summary>
    Task<VentaDto> ConfirmarAsync(int idReserva);

    /// <summary>
    /// Venta cobrada por Pagos (evento pago.confirmado). No lanza por reglas de negocio: si no puede
    /// emitir los boletos deja registrado venta.fallida (compensación) y devuelve el motivo.
    /// </summary>
    Task<ResultadoConfirmacionPago> ConfirmarPorPagoAsync(PagoConfirmadoEvento pago);
}

public interface IVentaService
{
    Task<VentaDto> ObtenerAsync(int id, UsuarioActual usuario);
    /// <summary>
    /// Anula boletos de la venta (todos si no se indican) y devuelve sus asientos a LIBRE.
    /// La venta queda ANULADA cuando ya no le quedan boletos vigentes.
    /// </summary>
    Task<VentaDto> AnularAsync(int idVenta, AnularDto dto, UsuarioActual usuario);
}
