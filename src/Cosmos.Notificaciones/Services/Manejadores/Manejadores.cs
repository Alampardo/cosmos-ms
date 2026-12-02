using Cosmos.Mensajeria;
using Cosmos.Notificaciones.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Cosmos.Notificaciones.Services.Manejadores;

// Un manejador por evento: arma el correo y lo registra. Son idempotentes por IdEvento (ver
// RegistroNotificaciones); el envío y sus reintentos los hace EnvioCorreosWorker.

/// <summary>Boletos emitidos (venta en ventanilla o en línea): correo con los códigos de los boletos.</summary>
public class BoletosEmitidosManejador(IRegistroNotificaciones registro, IOptions<CorreoOptions> opciones)
    : ManejadorEvento<BoletosEmitidosEvento>
{
    public override string Tipo => Eventos.BoletosEmitidos;

    protected override Task ManejarAsync(BoletosEmitidosEvento e, Sobre sobre, CancellationToken ct) =>
        registro.RegistrarAsync(sobre, e.IdReserva, $"Venta {e.IdVenta}", e.ClienteEmail, e.ClienteNombre,
            PlantillasCorreo.BoletosEmitidos(e, opciones.Value.UrlFrontend));
}

/// <summary>Boletos anulados: qué se anuló y cómo se devuelve el importe.</summary>
public class BoletosAnuladosManejador(IRegistroNotificaciones registro) : ManejadorEvento<BoletosAnuladosEvento>
{
    public override string Tipo => Eventos.BoletosAnulados;

    protected override Task ManejarAsync(BoletosAnuladosEvento e, Sobre sobre, CancellationToken ct) =>
        registro.RegistrarAsync(sobre, e.IdReserva, $"Venta {e.IdVenta}", e.ClienteEmail, e.ClienteNombre,
            PlantillasCorreo.BoletosAnulados(e));
}

/// <summary>Pago acreditado por la pasarela: comprobante del pago.</summary>
public class PagoConfirmadoManejador(IRegistroNotificaciones registro) : ManejadorEvento<PagoConfirmadoEvento>
{
    public override string Tipo => Eventos.PagoConfirmado;

    protected override Task ManejarAsync(PagoConfirmadoEvento e, Sobre sobre, CancellationToken ct) =>
        registro.RegistrarAsync(sobre, e.IdReserva, $"Pago {e.IdPago}", e.ClienteEmail, e.ClienteNombre,
            PlantillasCorreo.PagoConfirmado(e));
}
