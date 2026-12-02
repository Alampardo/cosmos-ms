using Cosmos.Ventas.Clients;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Cosmos.Ventas.Services;

/// <summary>
/// Orden de bloqueo usado en todo el servicio para evitar interbloqueos:
/// primero la fila de reserva, después las filas de viaje_asiento (ordenadas).
/// Crear una reserva solo bloquea asientos.
/// </summary>
public class ReservaService(
    IViajeRepository viajes,
    IReservaRepository reservas,
    IPersonaRepository personas,
    IVentaRepository ventas,
    IUnitOfWork uow,
    ICatalogoClient catalogo,
    IOptions<ReservasOptions> opciones,
    ILogger<ReservaService> logger) : IReservaService
{
    /// <summary>
    /// Límites de la compra sin cuenta, para que nadie bloquee un bus entero con tokens de invitado:
    /// pocos asientos por reserva, una reserva pendiente a la vez y correo obligatorio (es la única
    /// forma de contactar al comprador; Libélula también lo usa).
    /// </summary>
    private async Task ValidarInvitadoAsync(CrearReservaDto dto, UsuarioActual usuario)
    {
        var max = opciones.Value.MaxAsientosInvitado;
        if (dto.Asientos.Count > max)
            throw new BadRequestException($"Sin cuenta se compran hasta {max} asientos por vez. Inicie sesión para comprar más.");
        if (string.IsNullOrWhiteSpace(dto.Cliente.Email))
            throw new BadRequestException("Sin cuenta, el correo del comprador es obligatorio.");
        if (await reservas.PendienteDelUsuarioAsync(usuario.Id, DateTime.Now) is { } pendiente)
            throw new ConflictException($"Ya tiene la reserva {pendiente} pendiente de pago: páguela o cancélela antes de reservar otra.");
    }

    public async Task<ReservaDto> CrearAsync(CrearReservaDto dto, UsuarioActual usuario)
    {
        var numeros = dto.Asientos.Select(a => a.Numero).ToList();
        if (usuario.EsInvitado) await ValidarInvitadoAsync(dto, usuario);
        if (numeros.Distinct().Count() != numeros.Count)
            throw new BadRequestException("Hay números de asiento repetidos en la solicitud.");
        var documentos = dto.Asientos.Select(a => a.Pasajero.Documento.Trim()).ToList();
        if (documentos.Distinct(StringComparer.OrdinalIgnoreCase).Count() != documentos.Count)
            throw new BadRequestException("Un mismo pasajero no puede ocupar dos asientos del viaje.");

        var viaje = await viajes.ObtenerPorIdAsync(dto.IdViaje)
                    ?? throw new NotFoundException($"No existe el viaje {dto.IdViaje}.");
        var ahora = DateTime.Now;
        if (viaje.Estado != EstadoViaje.PROGRAMADO || viaje.FechaHoraSalida <= ahora)
            throw new ConflictException("El viaje ya no admite ventas.");

        var ocupados = await reservas.DocumentosOcupadosAsync(viaje.IdViaje, documentos, ahora);
        if (ocupados.Count > 0)
            throw new ConflictException($"Ya tienen asiento en este viaje: {string.Join(", ", ocupados)}.");

        // Precio: tarifa vigente de (ruta, tipo de servicio del bus). Se cotiza aquí, antes
        // del pago, y se copia a la reserva; la confirmación lo pasa intacto al boleto.
        var tarifa = await catalogo.ObtenerTarifaVigenteAsync(viaje.IdRuta, viaje.IdTipoServicio, DateOnly.FromDateTime(ahora));

        // Solo el personal que gestiona clientes (vendedor o admin, que ve el documento en ventanilla) puede
        // corregir los datos de un cliente ya registrado. Un invitado o un pasajero que reserva con un CI
        // existente solo completa lo que falte: así nadie cambia el nombre o el correo de otra persona, adonde
        // Notificaciones envía sus boletos y anulaciones.
        var idCliente = await personas.GuardarClienteAsync(new Cliente
        {
            Documento = dto.Cliente.Documento.Trim(), Nombres = dto.Cliente.Nombres.Trim(),
            Apellidos = dto.Cliente.Apellidos.Trim(), Telefono = dto.Cliente.Telefono?.Trim(),
            Email = dto.Cliente.Email?.Trim().ToLowerInvariant()
        }, actualizarExistente: usuario.Tiene(Permisos.ClientesGestionar));
        var idPasajeros = new Dictionary<short, int>();
        foreach (var a in dto.Asientos)
            idPasajeros[a.Numero] = await personas.GuardarPasajeroAsync(new Pasajero
            {
                Documento = a.Pasajero.Documento.Trim(), Nombres = a.Pasajero.Nombres.Trim(),
                Apellidos = a.Pasajero.Apellidos.Trim(), FechaNacimiento = a.Pasajero.FechaNacimiento,
                Telefono = a.Pasajero.Telefono?.Trim()
            });

        // ---------------- Sección crítica ----------------
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // BARRERA 1: quien llegue segundo espera aquí hasta que el primero haga COMMIT,
            // y entonces lee el estado ya actualizado.
            var asientos = await viajes.BloquearAsientosAsync(viaje.IdViaje, numeros);
            var faltantes = numeros.Except(asientos.Select(a => a.Numero)).ToList();
            if (faltantes.Count > 0)
                throw new NotFoundException($"El viaje no tiene los asientos: {string.Join(", ", faltantes)}.");

            ahora = DateTime.Now;
            var bloqueantes = await reservas.ObtenerPorIdsAsync(
                asientos.Where(a => a.IdReserva is not null).Select(a => a.IdReserva!.Value));

            foreach (var a in asientos)
            {
                var libre = a.Estado == EstadoAsiento.LIBRE ||
                            (a.Estado == EstadoAsiento.RESERVADO && a.IdReserva is { } idR &&
                             bloqueantes.TryGetValue(idR, out var r) && r.Vencida(ahora));
                if (!libre)
                    throw new ConflictException(
                        $"El asiento {a.Numero} ya está {(a.Estado == EstadoAsiento.VENDIDO ? "vendido" : "reservado")}.");
            }

            var reserva = new Reserva
            {
                IdViaje = viaje.IdViaje,
                IdCliente = idCliente,
                IdUsuario = usuario.Id,
                Username = usuario.Username,
                Sucursal = usuario.Sucursal,
                FechaCreacion = ahora,
                ExpiraEn = ahora.AddMinutes(opciones.Value.MinutosExpiracion),
                Total = tarifa.Precio * asientos.Count,
                Detalle = asientos.Select(a => new ReservaAsiento
                {
                    IdViajeAsiento = a.IdViajeAsiento, NumeroAsiento = a.Numero,
                    IdPasajero = idPasajeros[a.Numero], Precio = tarifa.Precio, IdTarifa = tarifa.IdTarifa
                }).ToList()
            };
            await reservas.AgregarAsync(reserva);
            foreach (var a in asientos)
            {
                a.Estado = EstadoAsiento.RESERVADO;
                a.Reserva = reserva;
            }

            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
            return await ObtenerDto(reserva.IdReserva);
        }
    }

    public async Task<ReservaDto> ObtenerAsync(int id, UsuarioActual usuario)
    {
        var r = await reservas.ObtenerCompletaAsync(id) ?? throw new NotFoundException($"No existe la reserva {id}.");
        if (r.IdUsuario != usuario.Id && !usuario.Tiene(Permisos.VentasVer))
            throw new ForbiddenException("No puede ver reservas de otros usuarios.");
        if (r.Vencida(DateTime.Now))
        {
            // Vencida pero el proceso en segundo plano todavía no pasó: se libera ahora, así nadie ve
            // como PENDIENTE una reserva que ya no puede pagarse (la pantalla de pago llega a 00:00).
            await LiberarVencidasAsync(r.IdViaje);
            r = (await reservas.ObtenerCompletaAsync(id))!;
        }
        return r.ToDto(await ventas.ObtenerIdPorReservaAsync(id));
    }

    public async Task CancelarAsync(int id, UsuarioActual usuario)
    {
        await using var tx = await uow.IniciarTransaccionAsync();
        var reserva = await reservas.BloquearAsync(id) ?? throw new NotFoundException($"No existe la reserva {id}.");
        if (reserva.IdUsuario != usuario.Id && !usuario.Tiene(Permisos.VentasAnular))
            throw new ForbiddenException("No puede cancelar reservas de otros usuarios.");
        if (reserva.Estado != EstadoReserva.PENDIENTE)
            throw new ConflictException($"La reserva está {reserva.Estado} y no puede cancelarse.");

        await LiberarAsientos(reserva, EstadoReserva.CANCELADA);
        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();
    }

    public async Task<bool> CancelarPorPagoRechazadoAsync(int idReserva, int idPago, string motivo)
    {
        await using var tx = await uow.IniciarTransaccionAsync();
        var reserva = await reservas.BloquearAsync(idReserva);
        if (reserva is null || reserva.Estado != EstadoReserva.PENDIENTE)
        {
            logger.LogInformation("pago.rechazado {IdPago}: la reserva {IdReserva} ya está {Estado}; nada que hacer.",
                idPago, idReserva, reserva?.Estado.ToString() ?? "inexistente");
            return false;
        }

        await LiberarAsientos(reserva, EstadoReserva.CANCELADA);
        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();
        logger.LogInformation("Reserva {IdReserva} cancelada por pago rechazado {IdPago}: {Motivo}", idReserva, idPago, motivo);
        return true;
    }

    public async Task<int> LiberarVencidasAsync(int? idViaje = null)
    {
        await using var tx = await uow.IniciarTransaccionAsync();
        var vencidas = await reservas.BloquearVencidasAsync(DateTime.Now, idViaje);
        foreach (var r in vencidas)
            await LiberarAsientos(r, EstadoReserva.EXPIRADA);

        await uow.GuardarCambiosAsync();
        await tx.CommitAsync();
        if (vencidas.Count > 0)
            logger.LogInformation("Reservas expiradas: {Ids}", string.Join(", ", vencidas.Select(r => r.IdReserva)));
        return vencidas.Count;
    }

    /// <summary>
    /// Pasa la reserva (ya bloqueada) a <paramref name="estadoFinal"/> y devuelve a LIBRE los
    /// asientos que todavía le pertenecen. Si otro ya tomó un asiento tras el vencimiento, no se toca.
    /// </summary>
    private async Task LiberarAsientos(Reserva reserva, EstadoReserva estadoFinal)
    {
        var ids = (await reservas.ObtenerDetalleAsync(reserva.IdReserva)).Select(d => d.IdViajeAsiento).ToList();
        if (ids.Count > 0)
            foreach (var a in await viajes.BloquearAsientosPorIdAsync(ids))
                if (a.IdReserva == reserva.IdReserva && a.Estado == EstadoAsiento.RESERVADO)
                {
                    a.Estado = EstadoAsiento.LIBRE;
                    a.IdReserva = null;
                }
        reserva.Estado = estadoFinal;
    }

    private async Task<ReservaDto> ObtenerDto(int id)
    {
        var r = await reservas.ObtenerCompletaAsync(id) ?? throw new NotFoundException($"No existe la reserva {id}.");
        return r.ToDto(await ventas.ObtenerIdPorReservaAsync(id));
    }
}
