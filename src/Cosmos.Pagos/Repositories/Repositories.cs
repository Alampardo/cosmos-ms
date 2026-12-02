using Cosmos.Pagos.Data;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cosmos.Pagos.Repositories;

public class UnitOfWork(PagosDbContext db) : IUnitOfWork
{
    public Task<IDbContextTransaction> IniciarTransaccionAsync() => db.Database.BeginTransactionAsync();
    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}

public class PagoRepository(PagosDbContext db) : IPagoRepository
{
    public async Task AgregarAsync(Pago pago) => await db.Pagos.AddAsync(pago);

    public Task<Pago?> ObtenerAsync(int id) => db.Pagos.AsNoTracking()
        .Include(p => p.Devoluciones)
        .FirstOrDefaultAsync(p => p.IdPago == id);

    // ToListAsync (no FirstOrDefault): así EF ejecuta el SQL tal cual, sin envolverlo en una subconsulta.
    public async Task<Pago?> BloquearAsync(int id) => (await db.Pagos
        .FromSqlInterpolated($"SELECT * FROM pago WHERE id_pago = {id} FOR UPDATE")
        .ToListAsync()).FirstOrDefault();

    public Task<Pago?> BuscarPorIdentificadorAsync(string identificador) =>
        db.Pagos.AsNoTracking().FirstOrDefaultAsync(p => p.Identificador == identificador);

    public Task<Pago?> BuscarPorTransaccionAsync(string idTransaccion) =>
        db.Pagos.AsNoTracking().FirstOrDefaultAsync(p => p.IdTransaccion == idTransaccion);

    public Task<Pago?> ObtenerActivoPorReservaAsync(int idReserva) => db.Pagos.AsNoTracking()
        .FirstOrDefaultAsync(p => p.IdReserva == idReserva &&
                                  (p.Estado == EstadoPago.PENDIENTE || p.Estado == EstadoPago.CONFIRMADO));

    public Task<List<Pago>> ListarAsync(int? idUsuario, int? idReserva, EstadoPago? estado) => db.Pagos.AsNoTracking()
        .Include(p => p.Devoluciones)
        .Where(p => (idUsuario == null || p.IdUsuario == idUsuario) &&
                    (idReserva == null || p.IdReserva == idReserva) &&
                    (estado == null || p.Estado == estado))
        .OrderByDescending(p => p.IdPago)
        .Take(200)
        .ToListAsync();
}

public class DevolucionRepository(PagosDbContext db) : IDevolucionRepository
{
    public async Task AgregarAsync(Devolucion devolucion) => await db.Devoluciones.AddAsync(devolucion);

    public Task<bool> ExisteClaveAsync(string clave) => db.Devoluciones.AnyAsync(d => d.Clave == clave);

    public async Task<decimal> TotalDevueltoAsync(int idPago) =>
        await db.Devoluciones.Where(d => d.IdPago == idPago).SumAsync(d => (decimal?)d.Monto) ?? 0m;

    public Task<Devolucion?> ObtenerAsync(int id) =>
        db.Devoluciones.AsNoTracking().FirstOrDefaultAsync(d => d.IdDevolucion == id);

    public async Task<Devolucion?> BloquearAsync(int id) => (await db.Devoluciones
        .FromSqlInterpolated($"SELECT * FROM devolucion WHERE id_devolucion = {id} FOR UPDATE")
        .ToListAsync()).FirstOrDefault();

    public Task<List<Devolucion>> ListarAsync(EstadoDevolucion? estado, int? idPago) => db.Devoluciones.AsNoTracking()
        .Where(d => (estado == null || d.Estado == estado) && (idPago == null || d.IdPago == idPago))
        .OrderByDescending(d => d.IdDevolucion)
        .Take(200)
        .ToListAsync();
}
