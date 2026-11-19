using Cosmos.Ventas.Models;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cosmos.Ventas.Repositories.Interfaces;

/// <summary>Transacción y guardado compartidos por todos los repositorios del request.</summary>
public interface IUnitOfWork
{
    Task<IDbContextTransaction> IniciarTransaccionAsync();
    Task GuardarCambiosAsync();
}

public record ViajeConConteo(Viaje Viaje, int TotalAsientos, int AsientosLibres);

public interface IViajeRepository
{
    Task AgregarAsync(Viaje viaje);
    Task<Viaje?> ObtenerPorIdAsync(int id);
    Task<ViajeConConteo?> ObtenerConConteoAsync(int id, DateTime ahora);
    Task<List<ViajeConConteo>> BuscarAsync(int? idOrigen, int? idDestino, DateOnly? fecha, DateTime ahora);
    Task<bool> ExisteHorarioFechaAsync(int idHorario, DateOnly fecha);
    /// <summary>Viaje no cancelado del mismo bus cuyo intervalo [salida, llegada] se cruza con el dado.</summary>
    Task<Viaje?> BuscarSolapadoDelBusAsync(int idBus, DateTime salida, DateTime llegada);
    Task<List<ViajeAsiento>> ListarAsientosAsync(int idViaje);

    /// <summary>
    /// BARRERA 1. SELECT ... FOR UPDATE sobre los asientos pedidos (ordenados por número
    /// para que dos transacciones los bloqueen en el mismo orden y no se interbloqueen).
    /// Debe llamarse dentro de una transacción; los bloqueos duran hasta el COMMIT.
    /// </summary>
    Task<List<ViajeAsiento>> BloquearAsientosAsync(int idViaje, IReadOnlyCollection<short> numeros);

    /// <summary>SELECT ... FOR UPDATE por clave primaria (ordenado por id).</summary>
    Task<List<ViajeAsiento>> BloquearAsientosPorIdAsync(IReadOnlyCollection<int> idsViajeAsiento);
}

public interface IReservaRepository
{
    Task AgregarAsync(Reserva reserva);
    /// <summary>Reserva con viaje, cliente y detalle (con pasajeros). Sin bloqueo.</summary>
    Task<Reserva?> ObtenerCompletaAsync(int id);
    /// <summary>SELECT ... FOR UPDATE de la reserva. Siempre se bloquea la reserva ANTES que sus asientos.</summary>
    Task<Reserva?> BloquearAsync(int id);
    /// <summary>SELECT ... FOR UPDATE de las reservas pendientes ya vencidas.</summary>
    Task<List<Reserva>> BloquearVencidasAsync(DateTime ahora, int? idViaje);
    Task<List<ReservaAsiento>> ObtenerDetalleAsync(int idReserva);
    Task<Dictionary<int, Reserva>> ObtenerPorIdsAsync(IEnumerable<int> ids);
    /// <summary>Documentos de pasajeros que ya tienen boleto vigente o reserva activa en el viaje.</summary>
    Task<List<string>> DocumentosOcupadosAsync(int idViaje, IReadOnlyCollection<string> documentos, DateTime ahora);
}

public interface IPersonaRepository
{
    /// <summary>INSERT ... ON DUPLICATE KEY UPDATE por documento (seguro ante altas simultáneas).</summary>
    Task<int> GuardarClienteAsync(Cliente cliente);
    Task<int> GuardarPasajeroAsync(Pasajero pasajero);
}

public interface IVentaRepository
{
    Task AgregarAsync(Venta venta);
    Task<Venta?> ObtenerCompletaAsync(int id);
    Task<int?> ObtenerIdPorReservaAsync(int idReserva);
    /// <summary>Cabecera de la venta de la reserva (sin boletos), o null.</summary>
    Task<Venta?> ObtenerPorReservaAsync(int idReserva);
    /// <summary>SELECT ... FOR UPDATE de la venta. Al anular se bloquea la venta ANTES que sus asientos.</summary>
    Task<Venta?> BloquearAsync(int id);
    Task<List<Boleto>> ObtenerBoletosAsync(int idVenta);
}
