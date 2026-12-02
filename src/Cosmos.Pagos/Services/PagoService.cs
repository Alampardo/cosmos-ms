using System.Security.Cryptography;
using Cosmos.Pagos.Clients;
using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Exceptions;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Pasarelas;
using Cosmos.Pagos.Repositories.Interfaces;
using Cosmos.Pagos.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MySqlConnector;

namespace Cosmos.Pagos.Services;

public class PagoService(
    IPagoRepository pagos,
    IUnitOfWork uow,
    IVentasClient ventas,
    IPasarelaPago pasarela,
    IAcreditacionService acreditacion,
    IOptions<PasarelaOptions> opciones,
    ILogger<PagoService> logger) : IPagoService
{
    /// <summary>No se cobra una reserva a la que le quedan menos de estos segundos: no alcanzaría a pagarse.</summary>
    private const int MargenSegundos = 30;

    public async Task<(PagoDto Pago, bool Creado)> CrearAsync(CrearPagoDto dto, UsuarioActual usuario)
    {
        // El monto SIEMPRE sale de Ventas. Con el JWT del usuario: Ventas solo responde si la reserva es
        // suya (o si tiene VENTAS_VER), así nadie puede pedir el cobro de una reserva ajena.
        var reserva = await ventas.ObtenerReservaAsync(dto.IdReserva);
        var ahora = DateTime.Now;
        if (reserva.Estado != "PENDIENTE")
            throw new ConflictException($"La reserva {reserva.IdReserva} está {reserva.Estado}: no se puede cobrar.");
        if (reserva.ExpiraEn <= ahora.AddSeconds(MargenSegundos))
            throw new ConflictException($"La reserva {reserva.IdReserva} vence a las {reserva.ExpiraEn:HH:mm:ss}: reserve de nuevo.");

        var lineas = reserva.Asientos.Select(a => new LineaCobro(
            $"Pasaje {reserva.Origen} - {reserva.Destino} {reserva.FechaHoraSalida:dd/MM/yyyy HH:mm}, " +
            $"asiento {a.NumeroAsiento} ({a.Pasajero.Nombres} {a.Pasajero.Apellidos})",
            1, a.Precio, 0m)).ToList();
        if (lineas.Count == 0 || lineas.Sum(l => l.Cantidad * (l.CostoUnitario - l.DescuentoUnitario)) != reserva.Total)
            throw new ServicioExternoException($"Ventas informó una reserva inconsistente ({reserva.IdReserva}).");

        var existente = await pagos.ObtenerActivoPorReservaAsync(reserva.IdReserva);
        if (existente?.Estado == EstadoPago.CONFIRMADO)
            throw new ConflictException($"La reserva {reserva.IdReserva} ya está pagada (pago {existente.IdPago}).");
        if (existente is not null)
            return ((await pagos.ObtenerAsync(existente.IdPago))!.ToDto(), false); // mismo QR, no se cobra dos veces

        var pago = new Pago
        {
            IdReserva = reserva.IdReserva,
            IdUsuario = usuario.Id,
            Username = usuario.Username,
            Monto = reserva.Total,
            Moneda = "BOB",
            Pasarela = pasarela.Nombre,
            Identificador = "CSM-PAG-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)),
            Estado = EstadoPago.PENDIENTE,
            FechaCreacion = ahora,
            FechaExpiracion = reserva.ExpiraEn,
            EmailCliente = reserva.Cliente.Email ?? usuario.Email,
            NombreCliente = $"{reserva.Cliente.Nombres} {reserva.Cliente.Apellidos}"
        };
        await pagos.AgregarAsync(pago);
        try
        {
            await uow.GuardarCambiosAsync();
        }
        catch (DbUpdateException ex) when (EsDuplicado(ex))
        {
            // Dos pedidos simultáneos de la misma reserva: uq_pago_reserva_activa dejó pasar solo a uno.
            var ganador = await pagos.ObtenerActivoPorReservaAsync(reserva.IdReserva)
                          ?? throw new ConflictException("Otro pedido de cobro de esta reserva está en curso; intente de nuevo.");
            return ((await pagos.ObtenerAsync(ganador.IdPago))!.ToDto(), false);
        }

        CobroGenerado cobro;
        try
        {
            var cliente = new ClienteCobro(reserva.Cliente.Documento, reserva.Cliente.Nombres, reserva.Cliente.Apellidos,
                                           reserva.Cliente.Email ?? usuario.Email);
            cobro = await pasarela.GenerarCobroAsync(new SolicitudCobro(
                pago.Identificador,
                $"Flota Cosmos - reserva {reserva.IdReserva}: {reserva.Origen} - {reserva.Destino}, {lineas.Count} pasaje(s)",
                pago.Monto, pago.Moneda, cliente, lineas,
                opciones.Value.CallbackUrl,
                $"{opciones.Value.UrlRetorno}?pago={pago.IdPago}"));
        }
        catch (Exception ex)
        {
            // Sin cobro no hay nada que confirmar: ERROR libera la reserva para reintentar (no publica eventos).
            pago.Estado = EstadoPago.ERROR;
            pago.Motivo = ex is AppException ? ex.Message : "No se pudo generar el cobro en la pasarela.";
            await uow.GuardarCambiosAsync();
            logger.LogWarning(ex, "No se generó el cobro del pago {IdPago} en {Pasarela}", pago.IdPago, pasarela.Nombre);
            if (ex is AppException) throw;
            throw new ServicioExternoException(pago.Motivo);
        }

        pago.IdTransaccion = cobro.IdTransaccion;
        pago.UrlPasarela = cobro.UrlPasarela;
        pago.Qr = cobro.Qr;
        pago.CodigoRecaudacion = cobro.CodigoRecaudacion;
        await uow.GuardarCambiosAsync();
        logger.LogInformation("Pago {IdPago} creado: reserva {IdReserva}, Bs {Monto}, {Pasarela} {IdTransaccion}",
            pago.IdPago, pago.IdReserva, pago.Monto, pago.Pasarela, pago.IdTransaccion);
        return ((await pagos.ObtenerAsync(pago.IdPago))!.ToDto(), true);
    }

    public async Task<PagoDto> ObtenerAsync(int id, UsuarioActual usuario)
    {
        var pago = await pagos.ObtenerAsync(id) ?? throw new NotFoundException($"No existe el pago {id}.");
        Autorizar(pago, usuario);

        if (pago.EsperaPasarela)
        {
            try
            {
                pago = await acreditacion.VerificarAsync(id, "consulta");
            }
            catch (ServicioExternoException ex)
            {
                // La pasarela no responde: se informa el último estado conocido; la próxima consulta reintenta.
                logger.LogWarning("No se pudo verificar el pago {IdPago}: {Error}", id, ex.Message);
            }
        }
        return pago.ToDto();
    }

    public async Task<List<PagoDto>> ListarAsync(int? idReserva, EstadoPago? estado, UsuarioActual usuario)
    {
        var idUsuario = usuario.Tiene(Permisos.PagosGestionar) ? (int?)null : usuario.Id;
        return (await pagos.ListarAsync(idUsuario, idReserva, estado)).Select(p => p.ToDto()).ToList();
    }

    private static void Autorizar(Pago pago, UsuarioActual usuario)
    {
        if (pago.IdUsuario != usuario.Id && !usuario.Tiene(Permisos.PagosGestionar))
            throw new ForbiddenException("No puede ver pagos de otros usuarios.");
    }

    private static bool EsDuplicado(Exception? ex)
    {
        for (; ex is not null; ex = ex.InnerException)
            if (ex is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry }) return true;
        return false;
    }
}
