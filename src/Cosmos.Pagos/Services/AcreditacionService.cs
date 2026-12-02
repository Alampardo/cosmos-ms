using Cosmos.Mensajeria;
using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Exceptions;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Pasarelas;
using Cosmos.Pagos.Repositories.Interfaces;
using Cosmos.Pagos.Services.Interfaces;

namespace Cosmos.Pagos.Services;

/// <summary>
/// Decide si un pago está acreditado. Regla de seguridad: el aviso de la pasarela (callback) NO es
/// prueba de pago; cualquiera podría llamar a la URL pública. Siempre se vuelve a preguntar a la
/// pasarela por la transacción y se compara el monto acreditado con el monto cobrado.
/// </summary>
public class AcreditacionService(
    IPagoRepository pagos,
    IDevolucionRepository devoluciones,
    IUnitOfWork uow,
    IPasarelaPago pasarela,
    IOutbox outbox,
    ILogger<AcreditacionService> logger) : IAcreditacionService
{
    /// <summary>Estado que se responde a un aviso inválido. HTTP 200 igual: reintentarlo no lo haría válido.</summary>
    public const string Descartado = "DESCARTADO";

    public async Task<AvisoRecibidoDto> ProcesarAvisoAsync(string? identificador, string? idTransaccion, string? remitente = null)
    {
        identificador = string.IsNullOrWhiteSpace(identificador) ? null : identificador.Trim();
        idTransaccion = string.IsNullOrWhiteSpace(idTransaccion) ? null : idTransaccion.Trim();

        AvisoRecibidoDto Descartar(string motivo)
        {
            logger.LogWarning("Aviso de pasarela DESCARTADO ({Motivo}): identificador={Identificador} transaction_id={IdTransaccion} remitente={Remitente}",
                motivo, identificador, idTransaccion, remitente);
            return new AvisoRecibidoDto(identificador ?? "", Descartado);
        }

        if (identificador is null && idTransaccion is null) return Descartar("sin identificador ni transaction_id");

        // 1. El identificador debe ser un cobro nuestro. Si no vino, se busca por la transacción del aviso:
        //    la que nos dio la pasarela o, como hace Libélula en la práctica, nuestro propio identificador.
        var pago = identificador is not null
            ? await pagos.BuscarPorIdentificadorAsync(identificador)
            : await pagos.BuscarPorTransaccionAsync(idTransaccion!) ?? await pagos.BuscarPorIdentificadorAsync(idTransaccion!);
        if (pago is null) return Descartar("identificador desconocido");

        // 2. La transacción del aviso debe corresponder a ese cobro. Libélula (producción, verificado el
        //    2026-11-25) manda en transaction_id el IDENTIFICADOR de la deuda, no el id_transaccion que
        //    devolvió al registrarla; se aceptan los dos. No abre nada: el pago se confirma recién en el
        //    paso 4, consultando a la pasarela.
        if (idTransaccion is not null && idTransaccion != pago.IdTransaccion && idTransaccion != pago.Identificador)
            return Descartar($"transaction_id distinto del registrado para {pago.Identificador}");

        // 3. Ya resuelto (aviso repetido, o la consulta del frontend llegó antes): no se hace nada.
        if (!pago.EsperaPasarela)
        {
            logger.LogInformation("Aviso repetido para {Identificador}: el pago ya está {Estado}.", pago.Identificador, pago.Estado);
            return new AvisoRecibidoDto(pago.Identificador, pago.Estado.ToString());
        }

        // 4. Recién ahora se pregunta a la pasarela; el monto se compara dentro de VerificarAsync.
        var verificado = await VerificarAsync(pago.IdPago, "callback");
        return new AvisoRecibidoDto(pago.Identificador, verificado.Estado.ToString());
    }

    public async Task<Pago> VerificarAsync(int idPago, string origen)
    {
        var actual = await pagos.ObtenerAsync(idPago) ?? throw new NotFoundException($"No existe el pago {idPago}.");
        if (!actual.EsperaPasarela) return actual; // ya resuelto: avisos repetidos no hacen nada

        // Consulta a la pasarela FUERA de la transacción (es una llamada de red).
        var estado = await pasarela.VerificarAsync(actual.Identificador, actual.IdTransaccion, actual.FechaCreacion);

        var publicar = false;
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            // Callback y consulta periódica pueden llegar juntos: el segundo espera aquí y, al ver el
            // pago ya resuelto, no hace nada. Así cada pago genera UN solo evento.
            var pago = (await pagos.BloquearAsync(idPago))!;
            if (!pago.EsperaPasarela)
            {
                await tx.CommitAsync();
                return (await pagos.ObtenerAsync(idPago))!;
            }

            var ahora = DateTime.Now;
            switch (estado.Estado)
            {
                case EstadoTransaccion.Pagada:
                    var acreditado = estado.MontoPagado ?? 0m;
                    var tarde = pago.Estado == EstadoPago.VENCIDO || ahora > pago.FechaExpiracion;
                    pago.MontoAcreditado = acreditado;
                    pago.FechaAcreditacion = estado.FechaPago ?? ahora;
                    if (acreditado == pago.Monto)
                    {
                        pago.Estado = EstadoPago.CONFIRMADO;
                        pago.Motivo = tarde ? "Acreditado después del vencimiento de la reserva." : null;
                        // Aunque haya llegado tarde se publica: decidir si aún se puede vender es de Ventas.
                        // Si ya no puede, responderá venta.fallida y aquí se registrará la devolución.
                        outbox.Agregar(Eventos.PagoConfirmado, new PagoConfirmadoEvento(
                            pago.IdReserva, pago.IdPago, acreditado, pago.Moneda, pago.FechaAcreditacion.Value,
                            pago.Pasarela, pago.IdTransaccion, pago.EmailCliente, pago.NombreCliente));
                    }
                    else
                    {
                        // Pagó otro importe: no se emite la venta y se devuelve lo que haya entrado.
                        pago.Estado = EstadoPago.RECHAZADO;
                        pago.Motivo = $"La pasarela acreditó Bs {acreditado:0.00} y se cobraban Bs {pago.Monto:0.00}.";
                        outbox.Agregar(Eventos.PagoRechazado, new PagoRechazadoEvento(pago.IdReserva, pago.IdPago, pago.Motivo));
                        if (acreditado > 0)
                            await devoluciones.AgregarAsync(new Devolucion
                            {
                                IdPago = pago.IdPago, Monto = acreditado, Motivo = MotivoDevolucion.MONTO_INCORRECTO,
                                Detalle = pago.Motivo, Clave = $"MONTO_INCORRECTO:{pago.IdPago}", FechaRegistro = ahora
                            });
                    }
                    publicar = true;
                    break;

                case EstadoTransaccion.Rechazada:
                    pago.Estado = EstadoPago.RECHAZADO;
                    pago.Motivo = estado.Detalle ?? "Pago rechazado por la pasarela.";
                    outbox.Agregar(Eventos.PagoRechazado, new PagoRechazadoEvento(pago.IdReserva, pago.IdPago, pago.Motivo));
                    publicar = true;
                    break;

                case EstadoTransaccion.Pendiente:
                    if (pago.Estado == EstadoPago.PENDIENTE && ahora >= pago.FechaExpiracion)
                    {
                        // Sin evento: Ventas libera los asientos por su cuenta al expirar la reserva.
                        // El cobro sigue abierto en la pasarela; si se paga tarde, entra la compensación.
                        pago.Estado = EstadoPago.VENCIDO;
                        pago.Motivo = "La reserva expiró sin que se acreditara el pago.";
                    }
                    break;
            }

            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
            if (publicar)
                logger.LogInformation("Pago {IdPago} {Estado} (verificado por {Origen}): {Motivo}",
                    pago.IdPago, pago.Estado, origen, pago.Motivo ?? "ok");
        }
        if (publicar) outbox.AvisarPublicador();
        return (await pagos.ObtenerAsync(idPago))!;
    }
}
