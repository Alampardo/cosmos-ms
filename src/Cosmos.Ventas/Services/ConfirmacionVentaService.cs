using System.Security.Cryptography;
using Cosmos.Mensajeria;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cosmos.Ventas.Services;

/// <summary>
/// Convierte una reserva PENDIENTE en venta con sus boletos. No depende de HTTP ni del usuario que
/// llama. La usan la confirmación directa (ventanilla) y el consumidor del evento pago.confirmado.
///
/// Con un pago, si la venta NO puede emitirse (reserva expirada, cancelada, ya vendida, monto
/// distinto...) se registra el evento venta.fallida en la MISMA transacción (outbox): es la
/// compensación del SAGA, para que Pagos devuelva el dinero.
/// </summary>
public class ConfirmacionVentaService(
    IReservaRepository reservas,
    IViajeRepository viajes,
    IVentaRepository ventas,
    IUnitOfWork uow,
    IOutbox outbox,
    ILogger<ConfirmacionVentaService> logger) : IConfirmacionVentaService
{
    public Task<VentaDto> ConfirmarAsync(int idReserva) => Confirmar(idReserva, pago: null);

    public async Task<ResultadoConfirmacionPago> ConfirmarPorPagoAsync(PagoConfirmadoEvento pago)
    {
        try
        {
            return new ResultadoConfirmacionPago(await Confirmar(pago.IdReserva, pago), null);
        }
        catch (VentaFallidaException ex)
        {
            return new ResultadoConfirmacionPago(null, ex.Message);
        }
    }

    private async Task<VentaDto> Confirmar(int idReserva, PagoConfirmadoEvento? pago)
    {
        int idVenta;
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // Bloqueo 1: la reserva. Dos confirmaciones simultáneas de la misma reserva
            // (doble clic, evento reentregado por RabbitMQ) quedan en fila aquí.
            var reserva = await reservas.BloquearAsync(idReserva);
            if (reserva is null)
                throw await Rechazar(tx, pago, idReserva, $"No existe la reserva {idReserva}.", noExiste: true);

            if (reserva.Estado == EstadoReserva.CONFIRMADA)
            {
                var existente = (await ventas.ObtenerPorReservaAsync(idReserva))!;
                if (pago is null || existente.IdPago == pago.IdPago)
                {
                    // Idempotente: la misma confirmación (o el mismo evento repetido) devuelve la venta ya emitida.
                    await tx.CommitAsync();
                    return await Obtener(existente.IdVenta);
                }
                // La reserva ya se vendió con otro cobro o en ventanilla: este pago sobra y debe devolverse.
                throw await Rechazar(tx, pago, idReserva,
                    $"La reserva {idReserva} ya fue vendida (venta {existente.IdVenta}); el pago {pago.IdPago} no se usó.");
            }

            if (reserva.Estado != EstadoReserva.PENDIENTE)
                throw await Rechazar(tx, pago, idReserva, $"La reserva {idReserva} está {reserva.Estado} y no puede confirmarse.");

            if (pago is not null && pago.Monto != reserva.Total)
                throw await Rechazar(tx, pago, idReserva,
                    $"El monto pagado (Bs {pago.Monto:0.00}) no coincide con el total de la reserva (Bs {reserva.Total:0.00}).");

            var detalle = await reservas.ObtenerDetalleAsync(idReserva);

            // Bloqueo 2: los asientos (BARRERA 1), siempre después de la reserva.
            var asientos = await viajes.BloquearAsientosPorIdAsync(detalle.Select(d => d.IdViajeAsiento).ToList());
            var ahora = DateTime.Now;

            if (reserva.Vencida(ahora))
            {
                foreach (var a in asientos.Where(a => a.IdReserva == idReserva && a.Estado == EstadoAsiento.RESERVADO))
                {
                    a.Estado = EstadoAsiento.LIBRE;
                    a.IdReserva = null;
                }
                reserva.Estado = EstadoReserva.EXPIRADA;
                throw await Rechazar(tx, pago, idReserva,
                    $"La reserva {idReserva} expiró a las {reserva.ExpiraEn:HH:mm}; los asientos fueron liberados.");
            }

            var ajeno = asientos.FirstOrDefault(a => a.IdReserva != idReserva || a.Estado != EstadoAsiento.RESERVADO);
            if (ajeno is not null)
                throw await Rechazar(tx, pago, idReserva, $"El asiento {ajeno.Numero} ya no pertenece a esta reserva.");

            var venta = new Venta
            {
                IdReserva = reserva.IdReserva,
                IdViaje = reserva.IdViaje,
                IdCliente = reserva.IdCliente,
                IdUsuarioVendedor = reserva.IdUsuario,
                UsernameVendedor = reserva.Username,
                Sucursal = reserva.Sucursal,
                Fecha = ahora,
                Total = reserva.Total,
                OrigenConfirmacion = pago is null ? OrigenConfirmacion.DIRECTA : OrigenConfirmacion.PAGOS,
                IdPago = pago?.IdPago,
                Boletos = detalle.Select(d => new Boleto
                {
                    Codigo = NuevoCodigo(),
                    IdViaje = reserva.IdViaje,
                    IdViajeAsiento = d.IdViajeAsiento,
                    NumeroAsiento = d.NumeroAsiento,
                    IdPasajero = d.IdPasajero,
                    Precio = d.Precio,          // precio congelado al reservar
                    IdTarifa = d.IdTarifa,
                    Estado = EstadoBoleto.VIGENTE
                }).ToList()
            };
            await ventas.AgregarAsync(venta);

            foreach (var a in asientos) a.Estado = EstadoAsiento.VENDIDO; // IdReserva queda como referencia
            reserva.Estado = EstadoReserva.CONFIRMADA;

            // BARRERA 2: si algo se hubiera escapado, uq_boleto_asiento_vigente hace fallar este INSERT
            // y la transacción entera se revierte (el middleware responde 409).
            await uow.GuardarCambiosAsync();
            idVenta = venta.IdVenta;

            // Evento para Reportes (modelo de lectura), ya con los ids de los boletos y en la MISMA
            // transacción: si la venta se revierte, el evento tampoco existe.
            outbox.Agregar(Eventos.BoletosEmitidos, EventoEmision((await ventas.ObtenerCompletaAsync(idVenta))!));
            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        outbox.AvisarPublicador();

        logger.LogInformation("Reserva {IdReserva} confirmada ({Origen}): venta {IdVenta}",
            idReserva, pago is null ? "directa" : $"pago {pago.IdPago}", idVenta);
        return await Obtener(idVenta);
    }

    /// <summary>
    /// Cierra la transacción guardando lo que haya cambiado (p. ej. la reserva marcada EXPIRADA) y
    /// devuelve la excepción a lanzar. Con un pago, agrega antes venta.fallida al outbox: el COMMIT
    /// deja juntos el estado de la reserva y el pedido de devolución.
    /// </summary>
    private async Task<AppException> Rechazar(IDbContextTransaction tx, PagoConfirmadoEvento? pago, int idReserva,
                                              string motivo, bool noExiste = false)
    {
        if (pago is not null)
            outbox.Agregar(Eventos.VentaFallida, new VentaFallidaEvento(idReserva, pago.IdPago, pago.Monto, motivo));

        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();

        if (pago is null)
            return noExiste ? new NotFoundException(motivo) : new ConflictException(motivo);

        outbox.AvisarPublicador();
        logger.LogWarning("Pago {IdPago} acreditado pero la venta no se emitió: {Motivo} -> venta.fallida", pago.IdPago, motivo);
        return new VentaFallidaException(motivo);
    }

    /// <summary>Datos desnormalizados de la venta para el lector: no necesita consultar a Ventas.</summary>
    private static BoletosEmitidosEvento EventoEmision(Venta v) => new(
        v.IdVenta, v.IdReserva, v.Fecha,
        v.OrigenConfirmacion == OrigenConfirmacion.PAGOS ? Canales.EnLinea : Canales.Ventanilla, v.IdPago,
        v.IdUsuarioVendedor, v.UsernameVendedor, v.Sucursal,
        v.Cliente.Documento, $"{v.Cliente.Nombres} {v.Cliente.Apellidos}",
        v.Viaje.Info(),
        v.Boletos.OrderBy(b => b.NumeroAsiento).Select(b => new BoletoEmitidoInfo(b.IdBoleto, b.Codigo, b.NumeroAsiento, b.Precio)).ToList(),
        v.Total, v.Cliente.Email);

    private async Task<VentaDto> Obtener(int idVenta) =>
        (await ventas.ObtenerCompletaAsync(idVenta))!.ToDto();

    private static string NuevoCodigo() => "CSM-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));

    private sealed class VentaFallidaException(string message) : ConflictException(message);
}

public class VentaService(
    IVentaRepository ventas,
    IViajeRepository viajes,
    IUnitOfWork uow,
    IOutbox outbox,
    ILogger<VentaService> logger) : IVentaService
{
    public async Task<VentaDto> ObtenerAsync(int id, UsuarioActual usuario)
    {
        var venta = await ventas.ObtenerCompletaAsync(id) ?? throw new NotFoundException($"No existe la venta {id}.");
        if (venta.IdUsuarioVendedor != usuario.Id && !usuario.Tiene(Permisos.VentasVer))
            throw new ForbiddenException("No puede ver ventas de otros usuarios.");
        return venta.ToDto();
    }

    public Task<PaginaDto<VentaResumenDto>> ListarAsync(DateOnly? desde, DateOnly? hasta, EstadoVenta? estado, string? texto,
                                                       Paginacion pagina, UsuarioActual usuario, int? idCliente = null) =>
        ventas.ListarAsync(usuario.Tiene(Permisos.VentasVer) ? null : usuario.Id, desde, hasta, estado, texto, pagina, idCliente);

    public Task<PaginaDto<BoletoHistorialDto>> ListarBoletosAsync(EstadoBoleto? estado, bool soloProximos, Paginacion pagina, UsuarioActual usuario) =>
        ventas.ListarBoletosAsync(usuario.Id, estado, soloProximos, DateTime.Now, pagina);

    public async Task<VentaDto> AnularAsync(int idVenta, AnularDto dto, UsuarioActual usuario)
    {
        var avisar = false;
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // Bloqueo 1: la venta (dos anulaciones simultáneas quedan en fila).
            var venta = await ventas.BloquearAsync(idVenta) ?? throw new NotFoundException($"No existe la venta {idVenta}.");
            if (venta.Estado == EstadoVenta.ANULADA)
                throw new ConflictException($"La venta {idVenta} ya está anulada.");

            var boletos = await ventas.ObtenerBoletosAsync(idVenta);
            var pedidos = dto.IdBoletos is { Count: > 0 } ids
                ? ids.Distinct().ToList()
                : boletos.Where(b => b.Estado == EstadoBoleto.VIGENTE).Select(b => b.IdBoleto).ToList();

            var ajenos = pedidos.Except(boletos.Select(b => b.IdBoleto)).ToList();
            if (ajenos.Count > 0)
                throw new NotFoundException($"La venta {idVenta} no tiene los boletos: {string.Join(", ", ajenos)}.");
            var aAnular = boletos.Where(b => pedidos.Contains(b.IdBoleto)).ToList();
            if (aAnular.Count == 0)
                throw new ConflictException($"La venta {idVenta} no tiene boletos vigentes para anular.");
            var noVigente = aAnular.FirstOrDefault(b => b.Estado != EstadoBoleto.VIGENTE);
            if (noVigente is not null)
                throw new ConflictException(noVigente.Estado == EstadoBoleto.REPROGRAMADO
                    ? $"El boleto {noVigente.Codigo} se reprogramó a otro viaje: anule el boleto nuevo."
                    : $"El boleto {noVigente.Codigo} ya está anulado.");

            // Cada boleto se valida contra SU viaje: uno reprogramado está en otro viaje que el de la venta.
            var viajesAnulados = new List<Viaje>();
            foreach (var idViaje in aAnular.Select(b => b.IdViaje).Distinct())
            {
                var viaje = await viajes.ObtenerPorIdAsync(idViaje);
                if (viaje!.FechaHoraSalida <= DateTime.Now || viaje.Estado != EstadoViaje.PROGRAMADO)
                    throw new ConflictException("El viaje ya partió o no está programado: sus boletos no pueden anularse.");
                viajesAnulados.Add(viaje);
            }

            // Bloqueo 2: los asientos (BARRERA 1), siempre después de la venta.
            var asientos = (await viajes.BloquearAsientosPorIdAsync(aAnular.Select(b => b.IdViajeAsiento).ToList()))
                .ToDictionary(a => a.IdViajeAsiento);

            var ahora = DateTime.Now;
            foreach (var b in aAnular)
            {
                b.Estado = EstadoBoleto.ANULADO; // numero_vigente pasa a NULL: el asiento puede venderse otra vez
                b.FechaAnulacion = ahora;
                b.IdUsuarioAnulo = usuario.Id;
                b.MotivoAnulacion = dto.Motivo.Trim();

                var a = asientos[b.IdViajeAsiento];
                if (a.Estado == EstadoAsiento.VENDIDO && a.IdReserva == venta.IdReserva)
                {
                    a.Estado = EstadoAsiento.LIBRE;
                    a.IdReserva = null;
                }
            }

            if (boletos.All(b => b.Estado != EstadoBoleto.VIGENTE))
                venta.Estado = EstadoVenta.ANULADA;

            // En la misma transacción que la anulación. Pagos devuelve el importe si la venta se cobró con QR
            // (IdPago); la de ventanilla (efectivo, IdPago null) se devuelve en caja. Reportes la descuenta.
            // El correo de Notificaciones muestra el viaje solo si todos los boletos anulados son del mismo
            // (tras una reprogramación, una venta puede tener boletos en dos viajes).
            var cliente = await ventas.ObtenerClienteAsync(venta.IdCliente);
            outbox.Agregar(Eventos.BoletosAnulados, new BoletosAnuladosEvento(
                venta.IdVenta, venta.IdReserva, venta.IdPago,
                aAnular.Select(b => new BoletoAnuladoInfo(b.IdBoleto, b.Codigo, b.NumeroAsiento, b.Precio)).ToList(),
                aAnular.Sum(b => b.Precio), usuario.Username, dto.Motivo.Trim(), ahora,
                cliente?.Email, cliente is null ? null : $"{cliente.Nombres} {cliente.Apellidos}",
                viajesAnulados.Count == 1 ? viajesAnulados[0].Info() : null));
            avisar = true;

            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
            logger.LogInformation("Venta {IdVenta}: {N} boleto(s) anulado(s) por el usuario {Usuario}",
                idVenta, aAnular.Count, usuario.Username);
        }
        if (avisar) outbox.AvisarPublicador();
        return (await ventas.ObtenerCompletaAsync(idVenta))!.ToDto();
    }

    /// <summary>
    /// HU32: traslada un boleto vigente a otro viaje de la misma ruta y del mismo tipo de servicio (por eso el
    /// precio no cambia y no hay cobro ni devolución). El boleto original pasa a REPROGRAMADO, conserva su
    /// historia y libera su asiento; se emite un boleto nuevo, en la misma venta, que apunta al original.
    /// </summary>
    public async Task<VentaDto> ReprogramarAsync(int idBoleto, ReprogramarDto dto, UsuarioActual usuario)
    {
        int idVenta;
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            idVenta = await ventas.ObtenerIdVentaDeBoletoAsync(idBoleto) ?? throw new NotFoundException($"No existe el boleto {idBoleto}.");

            // Bloqueo 1: la venta ANTES de leer el boleto (igual que la anulación), para que no compitan una
            // anulación y una reprogramación del mismo boleto.
            var venta = (await ventas.BloquearAsync(idVenta))!;
            var original = (await ventas.ObtenerBoletoAsync(idBoleto))!;
            if (original.Estado != EstadoBoleto.VIGENTE)
                throw new ConflictException($"El boleto {original.Codigo} está {original.Estado} y no puede reprogramarse.");

            var ahora = DateTime.Now;
            var viajeActual = (await viajes.ObtenerPorIdAsync(original.IdViaje))!;
            if (viajeActual.FechaHoraSalida <= ahora || viajeActual.Estado != EstadoViaje.PROGRAMADO)
                throw new ConflictException("El viaje del boleto ya partió o no está programado: no puede reprogramarse.");

            var destino = await viajes.ObtenerPorIdAsync(dto.IdViaje) ?? throw new NotFoundException($"No existe el viaje {dto.IdViaje}.");
            if (destino.IdViaje == viajeActual.IdViaje)
                throw new BadRequestException("Elija un viaje distinto del actual.");
            if (destino.IdRuta != viajeActual.IdRuta)
                throw new BadRequestException($"El nuevo viaje debe ser de la misma ruta ({viajeActual.Origen} → {viajeActual.Destino}).");
            if (destino.IdTipoServicio != viajeActual.IdTipoServicio)
                throw new BadRequestException($"El nuevo viaje debe ser del mismo tipo de servicio ({viajeActual.TipoServicio}), para conservar el precio.");
            if (destino.FechaHoraSalida <= ahora || destino.Estado != EstadoViaje.PROGRAMADO)
                throw new ConflictException("El nuevo viaje ya partió o no está programado.");
            if (await ventas.PasajeroTieneBoletoVigenteAsync(destino.IdViaje, original.IdPasajero))
                throw new ConflictException("El pasajero ya tiene un boleto vigente en ese viaje.");

            var asientoNuevo = (await viajes.ListarAsientosAsync(destino.IdViaje)).FirstOrDefault(a => a.Numero == dto.NumeroAsiento)
                ?? throw new NotFoundException($"El viaje {destino.IdViaje} no tiene el asiento {dto.NumeroAsiento}.");

            // Bloqueo 2 (BARRERA 1): ambos asientos en una sola llamada, ordenados por id, para no interbloquearse.
            var asientos = (await viajes.BloquearAsientosPorIdAsync([original.IdViajeAsiento, asientoNuevo.IdViajeAsiento]))
                .ToDictionary(a => a.IdViajeAsiento);
            var nuevo = asientos[asientoNuevo.IdViajeAsiento];
            if (nuevo.Estado != EstadoAsiento.LIBRE)
                throw new ConflictException($"El asiento {dto.NumeroAsiento} del nuevo viaje ya no está libre.");

            var motivo = dto.Motivo.Trim();
            original.Estado = EstadoBoleto.REPROGRAMADO; // numero_vigente pasa a NULL: el asiento queda libre
            original.FechaReprogramacion = ahora;
            original.IdUsuarioReprogramo = usuario.Id;
            original.MotivoReprogramacion = motivo;

            var anterior = asientos[original.IdViajeAsiento];
            if (anterior.Estado == EstadoAsiento.VENDIDO && anterior.IdReserva == venta.IdReserva)
            {
                anterior.Estado = EstadoAsiento.LIBRE;
                anterior.IdReserva = null;
            }
            // Como en la venta: el asiento vendido apunta a la reserva de la venta (así la anulación lo libera).
            nuevo.Estado = EstadoAsiento.VENDIDO;
            nuevo.IdReserva = venta.IdReserva;

            var boleto = new Boleto
            {
                Codigo = "CSM-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)),
                IdVenta = idVenta,
                IdViaje = destino.IdViaje,
                IdViajeAsiento = nuevo.IdViajeAsiento,
                NumeroAsiento = nuevo.Numero,
                IdPasajero = original.IdPasajero,
                Precio = original.Precio,
                IdTarifa = original.IdTarifa,
                Estado = EstadoBoleto.VIGENTE,
                IdBoletoOrigen = original.IdBoleto
            };
            venta.Boletos.Add(boleto);

            // BARRERA 2: uq_boleto_asiento_vigente (asiento del nuevo viaje) y uq_boleto_origen (una sola
            // reprogramación por boleto) hacen fallar el INSERT si algo se hubiera escapado.
            await uow.GuardarCambiosAsync();

            outbox.Agregar(Eventos.BoletoReprogramado, new BoletoReprogramadoEvento(
                idVenta, original.IdBoleto, original.Codigo, boleto.IdBoleto, boleto.Codigo, boleto.NumeroAsiento,
                destino.Info(), usuario.Username, motivo, ahora));
            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
            logger.LogInformation("Boleto {Codigo} reprogramado por {Usuario} al viaje {IdViaje}, asiento {Asiento}: nuevo boleto {Nuevo}",
                original.Codigo, usuario.Username, destino.IdViaje, boleto.NumeroAsiento, boleto.Codigo);
        }
        outbox.AvisarPublicador();
        return (await ventas.ObtenerCompletaAsync(idVenta))!.ToDto();
    }
}
