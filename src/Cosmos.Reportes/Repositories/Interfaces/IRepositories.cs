using Cosmos.Reportes.Models;

namespace Cosmos.Reportes.Repositories.Interfaces;

/// <summary>Escritura y consulta del modelo de lectura.</summary>
public interface ILecturaRepository
{
    /// <summary>Guarda el viaje con su capacidad (viaje.programado). Si ya existía sin capacidad, la completa.</summary>
    Task GuardarViajeAsync(ViajeLectura viaje);
    /// <summary>Crea el viaje solo si no existe (sin capacidad): lo conoce por una venta antes que por su programación.</summary>
    Task AsegurarViajeAsync(ViajeLectura viaje);
    /// <summary>Inserta los boletos que todavía no existen. Nunca sobrescribe uno ya guardado (ni su anulación).</summary>
    Task<int> InsertarBoletosAsync(IReadOnlyList<BoletoLectura> boletos);
    /// <summary>Marca ANULADOS los boletos que siguen VIGENTES. Devuelve cuántos cambió.</summary>
    Task<long> AnularBoletosAsync(IReadOnlyCollection<int> idBoletos, DateTime fecha, string? motivo, string? responsable);
    Task<BoletoLectura?> ObtenerBoletoAsync(int idBoleto);
    /// <summary>Marca REPROGRAMADO el boleto si sigue VIGENTE. Devuelve si lo cambió.</summary>
    Task<bool> ReprogramarBoletoAsync(int idBoleto, DateTime fecha, string motivo, string responsable, string reprogramadoA);
    /// <summary>Boletos anulados o reprogramados en el rango (por la fecha de la anulación o la reprogramación).</summary>
    Task<List<BoletoLectura>> BoletosAnuladosOReprogramadosEntreAsync(DateTime desde, DateTime hastaExclusive);
    /// <summary>Inserta el pago si no existe.</summary>
    Task<bool> InsertarPagoAsync(PagoLectura pago);

    Task<List<BoletoLectura>> BoletosVendidosEntreAsync(DateTime desde, DateTime hastaExclusive);
    Task<List<BoletoLectura>> BoletosAnuladosEntreAsync(DateTime desde, DateTime hastaExclusive);
    Task<List<ViajeLectura>> ViajesConSalidaEntreAsync(DateTime desde, DateTime hastaExclusive);
    Task<List<BoletoLectura>> BoletosVigentesDeViajesAsync(IReadOnlyCollection<int> idViajes);
    Task<List<PagoLectura>> PagosAcreditadosEntreAsync(DateTime desde, DateTime hastaExclusive);
}

/// <summary>Registro de eventos ya aplicados (idempotencia por IdEvento).</summary>
public interface IEventosProcesadosRepository
{
    Task<bool> YaProcesadoAsync(string idEvento);
    /// <summary>Registra el evento; si otro proceso ya lo registró, no falla.</summary>
    Task RegistrarAsync(EventoProcesado evento);
    Task<long> ContarAsync();
}
