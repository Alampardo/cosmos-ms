using Cosmos.Pagos.Models;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cosmos.Pagos.Repositories.Interfaces;

/// <summary>Transacción y guardado compartidos por todos los repositorios del request.</summary>
public interface IUnitOfWork
{
    Task<IDbContextTransaction> IniciarTransaccionAsync();
    Task GuardarCambiosAsync();
}

public interface IPagoRepository
{
    Task AgregarAsync(Pago pago);
    /// <summary>Pago con sus devoluciones, sin seguimiento.</summary>
    Task<Pago?> ObtenerAsync(int id);
    /// <summary>
    /// SELECT ... FOR UPDATE del pago. Callback y consulta periódica pueden verificar el mismo pago a
    /// la vez: el segundo espera aquí y ve el estado ya actualizado (un solo evento por pago).
    /// </summary>
    Task<Pago?> BloquearAsync(int id);
    Task<Pago?> BuscarPorIdentificadorAsync(string identificador);
    Task<Pago?> BuscarPorTransaccionAsync(string idTransaccion);
    /// <summary>Pago PENDIENTE o CONFIRMADO de la reserva (a lo sumo uno, por uq_pago_reserva_activa).</summary>
    Task<Pago?> ObtenerActivoPorReservaAsync(int idReserva);
    Task<List<Pago>> ListarAsync(int? idUsuario, int? idReserva, EstadoPago? estado);
}

public interface IDevolucionRepository
{
    Task AgregarAsync(Devolucion devolucion);
    Task<bool> ExisteClaveAsync(string clave);
    Task<decimal> TotalDevueltoAsync(int idPago);
    Task<Devolucion?> ObtenerAsync(int id);
    Task<Devolucion?> BloquearAsync(int id);
    Task<List<Devolucion>> ListarAsync(EstadoDevolucion? estado, int? idPago);
}
