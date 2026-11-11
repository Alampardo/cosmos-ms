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
}

/// <summary>
/// Paso 2, independiente de la reserva y de HTTP: hoy lo dispara el endpoint de
/// confirmación directa; más adelante lo llamará Pagos cuando el cobro se acredite.
/// Es idempotente: confirmar dos veces la misma reserva devuelve la misma venta.
/// </summary>
public interface IConfirmacionVentaService
{
    Task<VentaDto> ConfirmarAsync(int idReserva, OrigenConfirmacion origen);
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
