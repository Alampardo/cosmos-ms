using Cosmos.Mensajeria;
using Cosmos.Reportes.Services.Interfaces;

namespace Cosmos.Reportes.Services.Manejadores;

/// <summary>viaje.programado → colección viajes (capacidad para la ocupación).</summary>
public class ViajeProgramadoManejador(IProyeccionService proyeccion) : ManejadorEvento<ViajeProgramadoEvento>
{
    public override string Tipo => Eventos.ViajeProgramado;
    protected override Task ManejarAsync(ViajeProgramadoEvento e, Sobre sobre, CancellationToken ct) => proyeccion.AplicarViajeProgramadoAsync(e, sobre);
}

/// <summary>venta.boletos-emitidos → colección boletos.</summary>
public class BoletosEmitidosManejador(IProyeccionService proyeccion) : ManejadorEvento<BoletosEmitidosEvento>
{
    public override string Tipo => Eventos.BoletosEmitidos;
    protected override Task ManejarAsync(BoletosEmitidosEvento e, Sobre sobre, CancellationToken ct) => proyeccion.AplicarBoletosEmitidosAsync(e, sobre);
}

/// <summary>venta.boletos-anulados → marca los boletos ANULADOS.</summary>
public class BoletosAnuladosManejador(IProyeccionService proyeccion) : ManejadorEvento<BoletosAnuladosEvento>
{
    public override string Tipo => Eventos.BoletosAnulados;
    protected override Task ManejarAsync(BoletosAnuladosEvento e, Sobre sobre, CancellationToken ct) => proyeccion.AplicarBoletosAnuladosAsync(e, sobre);
}

/// <summary>venta.boleto-reprogramado → boleto original REPROGRAMADO y boleto nuevo en el otro viaje.</summary>
public class BoletoReprogramadoManejador(IProyeccionService proyeccion) : ManejadorEvento<BoletoReprogramadoEvento>
{
    public override string Tipo => Eventos.BoletoReprogramado;
    protected override Task ManejarAsync(BoletoReprogramadoEvento e, Sobre sobre, CancellationToken ct) => proyeccion.AplicarBoletoReprogramadoAsync(e, sobre);
}

/// <summary>pago.confirmado (pago acreditado) → colección pagos.</summary>
public class PagoConfirmadoManejador(IProyeccionService proyeccion) : ManejadorEvento<PagoConfirmadoEvento>
{
    public override string Tipo => Eventos.PagoConfirmado;
    protected override Task ManejarAsync(PagoConfirmadoEvento e, Sobre sobre, CancellationToken ct) => proyeccion.AplicarPagoConfirmadoAsync(e, sobre);
}
