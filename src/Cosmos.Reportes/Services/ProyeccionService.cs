using Cosmos.Mensajeria;
using Cosmos.Reportes.Models;
using Cosmos.Reportes.Repositories.Interfaces;
using Cosmos.Reportes.Services.Interfaces;

namespace Cosmos.Reportes.Services;

/// <summary>
/// Construye las colecciones de lectura a partir de los eventos. Dos defensas contra duplicados:
///  1. Idempotencia por IdEvento: un evento ya registrado en eventos_procesados no se vuelve a aplicar
///     (RabbitMQ entrega "al menos una vez" y el outbox puede publicar dos veces).
///  2. Operaciones que no duplican aunque se repitan: inserciones por el id de origen que ignoran los
///     existentes y una anulación que solo cambia boletos vigentes. Cubre el caso de que el proceso muera
///     después de aplicar y antes de registrar el evento.
/// </summary>
public class ProyeccionService(
    ILecturaRepository lectura,
    IEventosProcesadosRepository eventos,
    ILogger<ProyeccionService> logger) : IProyeccionService
{
    public Task AplicarViajeProgramadoAsync(ViajeProgramadoEvento e, Sobre sobre) =>
        UnaVez(sobre, () => lectura.GuardarViajeAsync(Viaje(e.Viaje, e.TotalAsientos, e.FechaProgramacion)));

    public Task AplicarBoletosEmitidosAsync(BoletosEmitidosEvento e, Sobre sobre) => UnaVez(sobre, async () =>
    {
        // El viaje puede no conocerse todavía (p. ej. programado antes de existir Reportes): se crea sin capacidad.
        await lectura.AsegurarViajeAsync(Viaje(e.Viaje, null, null));
        var nuevos = await lectura.InsertarBoletosAsync(e.Boletos.Select(b => new BoletoLectura
        {
            IdBoleto = b.IdBoleto, Codigo = b.Codigo, NumeroAsiento = b.NumeroAsiento, Precio = b.Precio,
            IdVenta = e.IdVenta, IdReserva = e.IdReserva, FechaVenta = e.FechaVenta, Canal = e.Canal, IdPago = e.IdPago,
            Sucursal = string.IsNullOrWhiteSpace(e.Sucursal) ? null : e.Sucursal.Trim(),
            IdUsuarioVendedor = e.IdUsuarioVendedor, Vendedor = e.UsernameVendedor,
            ClienteDocumento = e.ClienteDocumento, ClienteNombre = e.ClienteNombre,
            IdViaje = e.Viaje.IdViaje, IdRuta = e.Viaje.IdRuta, Ruta = NombreRuta(e.Viaje),
            FechaHoraSalida = e.Viaje.FechaHoraSalida, TipoServicio = e.Viaje.TipoServicio,
            Estado = EstadosBoleto.Vigente
        }).ToList());
        logger.LogInformation("Venta {IdVenta}: {Nuevos} de {Total} boleto(s) agregados al modelo de lectura.", e.IdVenta, nuevos, e.Boletos.Count);
    });

    public Task AplicarBoletosAnuladosAsync(BoletosAnuladosEvento e, Sobre sobre) => UnaVez(sobre, async () =>
    {
        var cambiados = await lectura.AnularBoletosAsync(e.Boletos.Select(b => b.IdBoleto).ToList(), e.FechaAnulacion ?? sobre.Fecha, e.Motivo);
        if (cambiados < e.Boletos.Count)
            logger.LogWarning("Anulación de la venta {IdVenta}: {Cambiados} de {Total} boleto(s) estaban vigentes en el modelo de lectura.",
                e.IdVenta, cambiados, e.Boletos.Count);
    });

    public Task AplicarPagoConfirmadoAsync(PagoConfirmadoEvento e, Sobre sobre) => UnaVez(sobre, () =>
        lectura.InsertarPagoAsync(new PagoLectura
        {
            IdPago = e.IdPago, IdReserva = e.IdReserva, Monto = e.Monto, Moneda = e.Moneda,
            FechaAcreditacion = e.FechaPago, Pasarela = e.Pasarela
        }));

    /// <summary>Aplica el evento solo si su IdEvento no se procesó antes, y lo registra.</summary>
    private async Task UnaVez(Sobre sobre, Func<Task> aplicar)
    {
        if (await eventos.YaProcesadoAsync(sobre.IdEvento))
        {
            logger.LogInformation("Evento {Tipo} {IdEvento} ya procesado: se ignora.", sobre.Tipo, sobre.IdEvento);
            return;
        }
        await aplicar();
        await eventos.RegistrarAsync(new EventoProcesado { IdEvento = sobre.IdEvento, Tipo = sobre.Tipo, FechaEvento = sobre.Fecha, Procesado = DateTime.Now });
    }

    private static ViajeLectura Viaje(ViajeInfo v, int? capacidad, DateTime? programado) => new()
    {
        IdViaje = v.IdViaje, IdRuta = v.IdRuta, Ruta = NombreRuta(v), Origen = v.Origen, Destino = v.Destino,
        FechaHoraSalida = v.FechaHoraSalida, TipoServicio = v.TipoServicio, Bus = v.BusNumeroInterno,
        Capacidad = capacidad, FechaProgramacion = programado
    };

    private static string NombreRuta(ViajeInfo v) => $"{v.Origen} → {v.Destino}";
}
