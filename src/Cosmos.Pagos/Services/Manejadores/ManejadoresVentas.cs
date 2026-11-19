using Cosmos.Mensajeria;
using Cosmos.Pagos.Services.Interfaces;

namespace Cosmos.Pagos.Services.Manejadores;

/// <summary>venta.fallida -> devolución de todo el pago (compensación del SAGA).</summary>
public class VentaFallidaManejador(IDevolucionService devoluciones) : ManejadorEvento<VentaFallidaEvento>
{
    public override string Tipo => Eventos.VentaFallida;

    protected override Task ManejarAsync(VentaFallidaEvento e, Sobre sobre, CancellationToken ct) =>
        devoluciones.RegistrarPorVentaFallidaAsync(e, sobre.IdEvento);
}

/// <summary>venta.boletos-anulados -> devolución del importe de los boletos anulados.</summary>
public class BoletosAnuladosManejador(IDevolucionService devoluciones) : ManejadorEvento<BoletosAnuladosEvento>
{
    public override string Tipo => Eventos.BoletosAnulados;

    protected override Task ManejarAsync(BoletosAnuladosEvento e, Sobre sobre, CancellationToken ct) =>
        devoluciones.RegistrarPorAnulacionAsync(e, sobre.IdEvento);
}
