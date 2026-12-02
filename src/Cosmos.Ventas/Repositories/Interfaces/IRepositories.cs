using Cosmos.Ventas.DTOs;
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
    /// <summary>Tramos (origen, destino) distintos de los viajes programados con salida futura.</summary>
    Task<List<(int IdOrigen, string Origen, int IdDestino, string Destino)>> TramosConSalidasAsync(DateTime ahora);
    Task<Viaje?> ObtenerPorIdAsync(int id);
    Task<ViajeConConteo?> ObtenerConConteoAsync(int id, DateTime ahora);
    /// <summary>Viajes PROGRAMADOS con salida futura, paginados en la base.</summary>
    Task<(List<ViajeConConteo> Items, int Total)> BuscarAsync(int? idOrigen, int? idDestino, DateOnly? fecha, DateTime ahora, Paginacion pagina);
    /// <summary>Todos los viajes (cualquier estado y fecha) para su gestión, paginados en la base.</summary>
    Task<(List<ViajeConConteo> Items, int Total)> ListarAsync(DateOnly? desde, DateOnly? hasta, int? idRuta, EstadoViaje? estado, DateTime ahora, Paginacion pagina);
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
    /// <summary>Id de una reserva PENDIENTE y no vencida del usuario, o null.</summary>
    Task<int?> PendienteDelUsuarioAsync(int idUsuario, DateTime ahora);
}

public interface IPersonaRepository
{
    /// <summary>
    /// INSERT ... ON DUPLICATE KEY UPDATE por documento (seguro ante altas simultáneas). Si el cliente ya existe:
    /// con actualizarExistente reemplaza nombre y contacto; sin él, solo completa teléfono y correo vacíos.
    /// </summary>
    Task<int> GuardarClienteAsync(Cliente cliente, bool actualizarExistente);
    Task<int> GuardarPasajeroAsync(Pasajero pasajero);
}

/// <summary>Gestión de clientes: ficha con el resumen de compras, alta, edición y baja.</summary>
public interface IClienteRepository
{
    /// <summary>Búsqueda por documento, nombre, teléfono o correo (texto) o por documento exacto, paginada en la base.</summary>
    Task<PaginaDto<ClienteFichaDto>> ListarAsync(string? texto, string? documento, Paginacion pagina);
    Task<ClienteFichaDto?> ObtenerFichaAsync(int id);
    /// <summary>Entidad con seguimiento de cambios, para editarla o eliminarla.</summary>
    Task<Cliente?> ObtenerAsync(int id);
    Task<bool> ExisteDocumentoAsync(string documento, int? excluirId = null);
    /// <summary>True si alguna reserva (y por lo tanto alguna venta) lo usa.</summary>
    Task<bool> TieneReservasAsync(int id);
    void Agregar(Cliente cliente);
    void Eliminar(Cliente cliente);
    Task GuardarCambiosAsync();
}

public interface IVentaRepository
{
    Task AgregarAsync(Venta venta);
    Task<Cliente?> ObtenerClienteAsync(int idCliente);
    Task<Venta?> ObtenerCompletaAsync(int id);
    Task<int?> ObtenerIdPorReservaAsync(int idReserva);
    /// <summary>Cabecera de la venta de la reserva (sin boletos), o null.</summary>
    Task<Venta?> ObtenerPorReservaAsync(int idReserva);
    /// <summary>SELECT ... FOR UPDATE de la venta. Al anular se bloquea la venta ANTES que sus asientos.</summary>
    Task<Venta?> BloquearAsync(int id);
    Task<List<Boleto>> ObtenerBoletosAsync(int idVenta);
    Task<int?> ObtenerIdVentaDeBoletoAsync(int idBoleto);
    /// <summary>Boleto para modificarlo dentro de una transacción (los asientos se bloquean aparte).</summary>
    Task<Boleto?> ObtenerBoletoAsync(int idBoleto);
    Task<bool> PasajeroTieneBoletoVigenteAsync(int idViaje, int idPasajero);
    /// <summary>Ventas (todas, o de un usuario) con filtros, paginadas en la base. idCliente: solo las de ese cliente.</summary>
    Task<PaginaDto<VentaResumenDto>> ListarAsync(int? idUsuario, DateOnly? desde, DateOnly? hasta, EstadoVenta? estado, string? texto, Paginacion pagina, int? idCliente = null);
    /// <summary>Boletos de las ventas hechas por el usuario, paginados en la base.</summary>
    Task<PaginaDto<BoletoHistorialDto>> ListarBoletosAsync(int idUsuario, EstadoBoleto? estado, bool soloProximos, DateTime ahora, Paginacion pagina);
}
