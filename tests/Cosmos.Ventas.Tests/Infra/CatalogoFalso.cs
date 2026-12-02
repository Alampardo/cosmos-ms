using Cosmos.Ventas.Clients;

namespace Cosmos.Ventas.Tests.Infra;

/// <summary>
/// Catálogo en memoria: horario 1 (ruta 1: ciudad 1 → 2, salida 20:00, 10 h, todos los días)
/// y buses con un plano de 8 asientos 2+2. El precio se puede cambiar para probar que el
/// boleto conserva el precio cotizado.
/// </summary>
public class CatalogoFalso : ICatalogoClient
{
    public decimal Precio { get; set; } = 120m;
    /// <summary>Buses dados de baja (baja lógica en Catálogo: siguen existiendo, con activo = false).</summary>
    public HashSet<int> BusesInactivos { get; } = [];
    /// <summary>Buses de tipo SEMICAMA (id 2); los demás son CAMA (id 3).</summary>
    public HashSet<int> BusesSemicama { get; } = [];

    private (int Id, string Nombre) Tipo(int idBus) => BusesSemicama.Contains(idBus) ? (2, "SEMICAMA") : (3, "CAMA");

    public Task<HorarioCatalogo> ObtenerHorarioAsync(int idHorario, CancellationToken ct = default) =>
        Task.FromResult(new HorarioCatalogo(idHorario, 1, "Santa Cruz de la Sierra", "Cochabamba",
            new TimeOnly(20, 0), new TimeOnly(6, 0), true, 600,
            ["LUN", "MAR", "MIE", "JUE", "VIE", "SAB", "DOM"], true));

    public Task<RutaCatalogo> ObtenerRutaAsync(int idRuta, CancellationToken ct = default) =>
        Task.FromResult(new RutaCatalogo(idRuta, 1, "Santa Cruz de la Sierra", 2, "Cochabamba", true));

    public Task<BusCatalogo> ObtenerBusAsync(int idBus, CancellationToken ct = default) =>
        Task.FromResult(new BusCatalogo(idBus, $"{100 + idBus}", $"{1000 + idBus}-TST", Tipo(idBus).Id, Tipo(idBus).Nombre,
            !BusesInactivos.Contains(idBus), 8));

    public Task<PlanoCatalogo> ObtenerPlanoAsync(int idBus, CancellationToken ct = default)
    {
        var asientos = new List<AsientoCatalogo>();
        short n = 0;
        for (byte fila = 1; fila <= 2; fila++)
            for (byte col = 1; col <= 4; col++)
                asientos.Add(new AsientoCatalogo(++n, n, 1, fila, col, col is 1 or 4 ? "VENTANA" : "PASILLO"));
        return Task.FromResult(new PlanoCatalogo(idBus, $"{100 + idBus}", $"{1000 + idBus}-TST", Tipo(idBus).Id, Tipo(idBus).Nombre, 1, 8, asientos));
    }

    public Task<TarifaCatalogo> ObtenerTarifaVigenteAsync(int idRuta, int idTipoServicio, DateOnly fecha, CancellationToken ct = default) =>
        Task.FromResult(new TarifaCatalogo(7, idRuta, idTipoServicio, "CAMA", Precio, new DateOnly(2026, 7, 1), null));
}
