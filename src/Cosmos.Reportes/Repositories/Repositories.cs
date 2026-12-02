using Cosmos.Reportes.Data;
using Cosmos.Reportes.Models;
using Cosmos.Reportes.Repositories.Interfaces;
using MongoDB.Driver;

namespace Cosmos.Reportes.Repositories;

public class LecturaRepository(MongoContexto db) : ILecturaRepository
{
    public Task GuardarViajeAsync(ViajeLectura v) =>
        db.Viajes.ReplaceOneAsync(x => x.IdViaje == v.IdViaje, v, new ReplaceOptions { IsUpsert = true });

    public Task AsegurarViajeAsync(ViajeLectura v) =>
        db.Viajes.UpdateOneAsync(x => x.IdViaje == v.IdViaje,
            Builders<ViajeLectura>.Update
                .SetOnInsert(x => x.IdRuta, v.IdRuta).SetOnInsert(x => x.Ruta, v.Ruta)
                .SetOnInsert(x => x.Origen, v.Origen).SetOnInsert(x => x.Destino, v.Destino)
                .SetOnInsert(x => x.FechaHoraSalida, v.FechaHoraSalida).SetOnInsert(x => x.TipoServicio, v.TipoServicio)
                .SetOnInsert(x => x.Bus, v.Bus).SetOnInsert(x => x.Capacidad, (int?)null),
            new UpdateOptions { IsUpsert = true });

    public async Task<int> InsertarBoletosAsync(IReadOnlyList<BoletoLectura> boletos)
    {
        if (boletos.Count == 0) return 0;
        try
        {
            await db.Boletos.InsertManyAsync(boletos, new InsertManyOptions { IsOrdered = false });
            return boletos.Count;
        }
        catch (MongoBulkWriteException<BoletoLectura> ex) when (ex.WriteErrors.All(e => e.Category == ServerErrorCategory.DuplicateKey))
        {
            // Algunos ya estaban (reproceso): se insertaron solo los nuevos y los existentes no se tocan.
            return boletos.Count - ex.WriteErrors.Count;
        }
    }

    public async Task<long> AnularBoletosAsync(IReadOnlyCollection<int> idBoletos, DateTime fecha, string? motivo, string? responsable)
    {
        var r = await db.Boletos.UpdateManyAsync(
            b => idBoletos.Contains(b.IdBoleto) && b.Estado == EstadosBoleto.Vigente,
            Builders<BoletoLectura>.Update
                .Set(b => b.Estado, EstadosBoleto.Anulado)
                .Set(b => b.FechaAnulacion, fecha)
                .Set(b => b.MotivoAnulacion, motivo)
                .Set(b => b.Responsable, responsable));
        return r.ModifiedCount;
    }

    public async Task<BoletoLectura?> ObtenerBoletoAsync(int idBoleto) =>
        await db.Boletos.Find(b => b.IdBoleto == idBoleto).FirstOrDefaultAsync();

    public async Task<bool> ReprogramarBoletoAsync(int idBoleto, DateTime fecha, string motivo, string responsable, string reprogramadoA)
    {
        var r = await db.Boletos.UpdateOneAsync(
            b => b.IdBoleto == idBoleto && b.Estado == EstadosBoleto.Vigente,
            Builders<BoletoLectura>.Update
                .Set(b => b.Estado, EstadosBoleto.Reprogramado)
                .Set(b => b.FechaReprogramacion, fecha)
                .Set(b => b.MotivoReprogramacion, motivo)
                .Set(b => b.Responsable, responsable)
                .Set(b => b.ReprogramadoA, reprogramadoA));
        return r.ModifiedCount > 0;
    }

    public Task<List<BoletoLectura>> BoletosAnuladosOReprogramadosEntreAsync(DateTime desde, DateTime hastaExclusive) =>
        db.Boletos.Find(b =>
            (b.Estado == EstadosBoleto.Anulado && b.FechaAnulacion >= desde && b.FechaAnulacion < hastaExclusive) ||
            (b.Estado == EstadosBoleto.Reprogramado && b.FechaReprogramacion >= desde && b.FechaReprogramacion < hastaExclusive))
          .ToListAsync();

    public async Task<bool> InsertarPagoAsync(PagoLectura pago)
    {
        try
        {
            await db.Pagos.InsertOneAsync(pago);
            return true;
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return false;
        }
    }

    /// <summary>
    /// Boletos vendidos en el rango. Un boleto REPROGRAMADO no cuenta: lo reemplaza el boleto nuevo, que conserva
    /// la fecha de venta, el canal, el vendedor y el precio del original (la venta se cuenta una sola vez).
    /// </summary>
    public Task<List<BoletoLectura>> BoletosVendidosEntreAsync(DateTime desde, DateTime hastaExclusive) =>
        db.Boletos.Find(b => b.FechaVenta >= desde && b.FechaVenta < hastaExclusive && b.Estado != EstadosBoleto.Reprogramado).ToListAsync();

    public Task<List<BoletoLectura>> BoletosAnuladosEntreAsync(DateTime desde, DateTime hastaExclusive) =>
        db.Boletos.Find(b => b.Estado == EstadosBoleto.Anulado && b.FechaAnulacion >= desde && b.FechaAnulacion < hastaExclusive).ToListAsync();

    public Task<List<ViajeLectura>> ViajesConSalidaEntreAsync(DateTime desde, DateTime hastaExclusive) =>
        db.Viajes.Find(v => v.FechaHoraSalida >= desde && v.FechaHoraSalida < hastaExclusive).ToListAsync();

    public Task<List<BoletoLectura>> BoletosVigentesDeViajesAsync(IReadOnlyCollection<int> idViajes) =>
        db.Boletos.Find(b => idViajes.Contains(b.IdViaje) && b.Estado == EstadosBoleto.Vigente).ToListAsync();

    public Task<List<PagoLectura>> PagosAcreditadosEntreAsync(DateTime desde, DateTime hastaExclusive) =>
        db.Pagos.Find(p => p.FechaAcreditacion >= desde && p.FechaAcreditacion < hastaExclusive).ToListAsync();
}

public class EventosProcesadosRepository(MongoContexto db) : IEventosProcesadosRepository
{
    public Task<bool> YaProcesadoAsync(string idEvento) => db.Eventos.Find(e => e.IdEvento == idEvento).AnyAsync();

    public async Task RegistrarAsync(EventoProcesado evento)
    {
        try { await db.Eventos.InsertOneAsync(evento); }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey) { /* ya estaba */ }
    }

    public Task<long> ContarAsync() => db.Eventos.CountDocumentsAsync(FilterDefinition<EventoProcesado>.Empty);
}
