using Cosmos.Mensajeria;
using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Exceptions;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Repositories.Interfaces;
using Cosmos.Pagos.Services.Interfaces;

namespace Cosmos.Pagos.Services;

/// <summary>
/// Transacción compensatoria del SAGA. Idempotente por <see cref="Devolucion.Clave"/>: si RabbitMQ
/// entrega dos veces el mismo evento, la segunda vez no registra nada. Nunca se devuelve más de lo
/// acreditado.
/// </summary>
public class DevolucionService(
    IPagoRepository pagos,
    IDevolucionRepository devoluciones,
    IUnitOfWork uow,
    ILogger<DevolucionService> logger) : IDevolucionService
{
    public Task<DevolucionDto?> RegistrarPorVentaFallidaAsync(VentaFallidaEvento e, string idEvento) =>
        Registrar(e.IdPago, p => p.MontoAcreditado ?? p.Monto, MotivoDevolucion.VENTA_FALLIDA,
            $"VENTA_FALLIDA:{e.IdPago}", e.Motivo, idEvento);

    public Task<DevolucionDto?> RegistrarPorAnulacionAsync(BoletosAnuladosEvento e, string idEvento) =>
        e.IdPago is not { } idPago
            ? Task.FromResult<DevolucionDto?>(null) // venta en efectivo (ventanilla): no hay pago que devolver
            : Registrar(idPago, _ => e.Boletos.Sum(b => b.Precio), MotivoDevolucion.BOLETOS_ANULADOS,
            "BOLETOS_ANULADOS:" + string.Join(",", e.Boletos.Select(b => b.IdBoleto).Order()),
            $"Venta {e.IdVenta}: {string.Join(", ", e.Boletos.Select(b => $"{b.Codigo} (asiento {b.NumeroAsiento})"))} " +
            $"anulado(s) por {e.AnuladoPor}{(string.IsNullOrWhiteSpace(e.Motivo) ? "" : $". Motivo: {e.Motivo}")}", idEvento);

    private async Task<DevolucionDto?> Registrar(int idPago, Func<Pago, decimal> calcularMonto, MotivoDevolucion motivo,
                                                 string clave, string detalle, string idEvento)
    {
        await using var tx = await uow.IniciarTransaccionAsync();
        // Bloquear el pago serializa las devoluciones del mismo pago (el tope se calcula sin carreras).
        var pago = await pagos.BloquearAsync(idPago);
        if (pago is null)
        {
            logger.LogWarning("Devolución {Clave}: no existe el pago {IdPago}; se ignora.", clave, idPago);
            return null;
        }
        if (await devoluciones.ExisteClaveAsync(clave))
        {
            logger.LogInformation("Devolución {Clave} ya registrada (evento repetido); no se duplica.", clave);
            return null;
        }
        if (pago.Estado is not (EstadoPago.CONFIRMADO or EstadoPago.DEVUELTO))
        {
            logger.LogWarning("Devolución {Clave}: el pago {IdPago} está {Estado}, no hay importe acreditado.", clave, idPago, pago.Estado);
            return null;
        }

        var monto = calcularMonto(pago);
        var disponible = (pago.MontoAcreditado ?? pago.Monto) - await devoluciones.TotalDevueltoAsync(idPago);
        if (monto <= 0 || monto > disponible)
        {
            logger.LogError("Devolución {Clave} de Bs {Monto} rechazada: solo quedan Bs {Disponible} del pago {IdPago}.",
                clave, monto, disponible, idPago);
            return null;
        }

        var d = new Devolucion
        {
            IdPago = idPago, Monto = monto, Motivo = motivo, Detalle = detalle.Length > 500 ? detalle[..500] : detalle,
            Clave = clave, IdEvento = idEvento, Estado = EstadoDevolucion.PENDIENTE, FechaRegistro = DateTime.Now
        };
        await devoluciones.AgregarAsync(d);
        if (monto == disponible) pago.Estado = EstadoPago.DEVUELTO;

        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();
        logger.LogInformation("Devolución {IdDevolucion} registrada: pago {IdPago}, Bs {Monto}, {Motivo}. Pago {Estado}.",
            d.IdDevolucion, idPago, monto, motivo, pago.Estado);
        return d.ToDto();
    }

    public async Task<List<DevolucionDto>> ListarAsync(EstadoDevolucion? estado, int? idPago) =>
        (await devoluciones.ListarAsync(estado, idPago)).Select(d => d.ToDto()).ToList();

    public async Task<DevolucionDto> ObtenerAsync(int id) =>
        (await devoluciones.ObtenerAsync(id) ?? throw new NotFoundException($"No existe la devolución {id}.")).ToDto();

    public async Task<DevolucionDto> ProcesarAsync(int id, UsuarioActual usuario)
    {
        await using var tx = await uow.IniciarTransaccionAsync();
        var d = await devoluciones.BloquearAsync(id) ?? throw new NotFoundException($"No existe la devolución {id}.");
        if (d.Estado == EstadoDevolucion.PROCESADA)
            throw new ConflictException($"La devolución {id} ya fue procesada.");
        d.Estado = EstadoDevolucion.PROCESADA;
        d.FechaProceso = DateTime.Now;
        d.IdUsuarioProceso = usuario.Id;
        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();
        return d.ToDto();
    }
}
