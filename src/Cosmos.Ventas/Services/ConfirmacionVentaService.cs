using System.Security.Cryptography;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services.Interfaces;

namespace Cosmos.Ventas.Services;

/// <summary>
/// Convierte una reserva PENDIENTE en venta con sus boletos. No depende de HTTP ni del
/// usuario que llama, para que Pagos pueda dispararla al acreditarse el cobro.
/// </summary>
public class ConfirmacionVentaService(
    IReservaRepository reservas,
    IViajeRepository viajes,
    IVentaRepository ventas,
    IUnitOfWork uow,
    ILogger<ConfirmacionVentaService> logger) : IConfirmacionVentaService
{
    public async Task<VentaDto> ConfirmarAsync(int idReserva, OrigenConfirmacion origen)
    {
        int idVenta;
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // Bloqueo 1: la reserva. Dos confirmaciones simultáneas de la misma reserva
            // (doble clic, reintento de Pagos) quedan en fila aquí.
            var reserva = await reservas.BloquearAsync(idReserva)
                          ?? throw new NotFoundException($"No existe la reserva {idReserva}.");

            if (reserva.Estado == EstadoReserva.CONFIRMADA)
            {
                // Idempotente: la segunda confirmación devuelve la venta ya emitida.
                idVenta = (await ventas.ObtenerIdPorReservaAsync(idReserva))!.Value;
                await tx.CommitAsync();
                return await Obtener(idVenta);
            }

            if (reserva.Estado != EstadoReserva.PENDIENTE)
                throw new ConflictException($"La reserva {idReserva} está {reserva.Estado} y no puede confirmarse.");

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
                await uow.GuardarCambiosAsync();
                await tx.CommitAsync();
                throw new ConflictException(
                    $"La reserva {idReserva} expiró a las {reserva.ExpiraEn:HH:mm}; los asientos fueron liberados.");
            }

            var ajeno = asientos.FirstOrDefault(a => a.IdReserva != idReserva || a.Estado != EstadoAsiento.RESERVADO);
            if (ajeno is not null)
                throw new ConflictException($"El asiento {ajeno.Numero} ya no pertenece a esta reserva.");

            var venta = new Venta
            {
                IdReserva = reserva.IdReserva,
                IdViaje = reserva.IdViaje,
                IdCliente = reserva.IdCliente,
                IdUsuarioVendedor = reserva.IdUsuario,
                UsernameVendedor = reserva.Username,
                Fecha = ahora,
                Total = reserva.Total,
                OrigenConfirmacion = origen,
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
            await tx.CommitAsync();
            idVenta = venta.IdVenta;
        }

        logger.LogInformation("Reserva {IdReserva} confirmada ({Origen}): venta {IdVenta}", idReserva, origen, idVenta);
        return await Obtener(idVenta);
    }

    private async Task<VentaDto> Obtener(int idVenta) =>
        (await ventas.ObtenerCompletaAsync(idVenta))!.ToDto();

    private static string NuevoCodigo() => "CSM-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));
}

public class VentaService(
    IVentaRepository ventas,
    IViajeRepository viajes,
    IUnitOfWork uow,
    ILogger<VentaService> logger) : IVentaService
{
    public async Task<VentaDto> ObtenerAsync(int id, UsuarioActual usuario)
    {
        var venta = await ventas.ObtenerCompletaAsync(id) ?? throw new NotFoundException($"No existe la venta {id}.");
        if (venta.IdUsuarioVendedor != usuario.Id && !usuario.Tiene(Permisos.VentasVer))
            throw new ForbiddenException("No puede ver ventas de otros usuarios.");
        return venta.ToDto();
    }

    public async Task<VentaDto> AnularAsync(int idVenta, AnularDto dto, UsuarioActual usuario)
    {
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // Bloqueo 1: la venta (dos anulaciones simultáneas quedan en fila).
            var venta = await ventas.BloquearAsync(idVenta) ?? throw new NotFoundException($"No existe la venta {idVenta}.");
            if (venta.Estado == EstadoVenta.ANULADA)
                throw new ConflictException($"La venta {idVenta} ya está anulada.");

            var viaje = await viajes.ObtenerPorIdAsync(venta.IdViaje);
            if (viaje!.FechaHoraSalida <= DateTime.Now || viaje.Estado != EstadoViaje.PROGRAMADO)
                throw new ConflictException("El viaje ya partió o no está programado: sus boletos no pueden anularse.");

            var boletos = await ventas.ObtenerBoletosAsync(idVenta);
            var pedidos = dto.IdBoletos is { Count: > 0 } ids
                ? ids.Distinct().ToList()
                : boletos.Where(b => b.Estado == EstadoBoleto.VIGENTE).Select(b => b.IdBoleto).ToList();

            var ajenos = pedidos.Except(boletos.Select(b => b.IdBoleto)).ToList();
            if (ajenos.Count > 0)
                throw new NotFoundException($"La venta {idVenta} no tiene los boletos: {string.Join(", ", ajenos)}.");
            var aAnular = boletos.Where(b => pedidos.Contains(b.IdBoleto)).ToList();
            var yaAnulado = aAnular.FirstOrDefault(b => b.Estado == EstadoBoleto.ANULADO);
            if (yaAnulado is not null)
                throw new ConflictException($"El boleto {yaAnulado.Codigo} ya está anulado.");

            // Bloqueo 2: los asientos (BARRERA 1), siempre después de la venta.
            var asientos = (await viajes.BloquearAsientosPorIdAsync(aAnular.Select(b => b.IdViajeAsiento).ToList()))
                .ToDictionary(a => a.IdViajeAsiento);

            var ahora = DateTime.Now;
            foreach (var b in aAnular)
            {
                b.Estado = EstadoBoleto.ANULADO; // numero_vigente pasa a NULL: el asiento puede venderse otra vez
                b.FechaAnulacion = ahora;
                b.IdUsuarioAnulo = usuario.Id;

                var a = asientos[b.IdViajeAsiento];
                if (a.Estado == EstadoAsiento.VENDIDO && a.IdReserva == venta.IdReserva)
                {
                    a.Estado = EstadoAsiento.LIBRE;
                    a.IdReserva = null;
                }
            }

            if (boletos.All(b => b.Estado == EstadoBoleto.ANULADO))
                venta.Estado = EstadoVenta.ANULADA;

            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
            logger.LogInformation("Venta {IdVenta}: {N} boleto(s) anulado(s) por el usuario {Usuario}",
                idVenta, aAnular.Count, usuario.Username);
        }
        return (await ventas.ObtenerCompletaAsync(idVenta))!.ToDto();
    }
}
