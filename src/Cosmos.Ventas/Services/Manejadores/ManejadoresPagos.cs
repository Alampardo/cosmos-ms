using Cosmos.Mensajeria;
using Cosmos.Ventas.Services.Interfaces;

namespace Cosmos.Ventas.Services.Manejadores;

/// <summary>
/// pago.confirmado -> emite la venta y los boletos con el MISMO método idempotente que la venta
/// directa. Un evento repetido devuelve la venta ya emitida (no duplica boletos). Si la reserva ya no
/// puede venderse, ConfirmarPorPagoAsync deja registrado venta.fallida (compensación) y aquí solo se
/// informa: el mensaje se confirma (ack) porque el caso quedó resuelto.
/// </summary>
public class PagoConfirmadoManejador(IConfirmacionVentaService confirmacion, ILogger<PagoConfirmadoManejador> logger)
    : ManejadorEvento<PagoConfirmadoEvento>
{
    public override string Tipo => Eventos.PagoConfirmado;

    protected override async Task ManejarAsync(PagoConfirmadoEvento pago, Sobre sobre, CancellationToken ct)
    {
        var r = await confirmacion.ConfirmarPorPagoAsync(pago);
        if (r.Emitida)
            logger.LogInformation("pago.confirmado {IdPago}: reserva {IdReserva} -> venta {IdVenta}, {N} boleto(s).",
                pago.IdPago, pago.IdReserva, r.Venta!.IdVenta, r.Venta.Boletos.Count);
        else
            logger.LogWarning("pago.confirmado {IdPago}: no se emitió la venta ({Motivo}); se publicó venta.fallida.",
                pago.IdPago, r.MotivoFallo);
    }
}

/// <summary>pago.rechazado -> cancela la reserva y libera los asientos (idempotente).</summary>
public class PagoRechazadoManejador(IReservaService reservas) : ManejadorEvento<PagoRechazadoEvento>
{
    public override string Tipo => Eventos.PagoRechazado;

    protected override Task ManejarAsync(PagoRechazadoEvento e, Sobre sobre, CancellationToken ct) =>
        reservas.CancelarPorPagoRechazadoAsync(e.IdReserva, e.IdPago, e.Motivo);
}
