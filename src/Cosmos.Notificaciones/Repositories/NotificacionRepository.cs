using Cosmos.Notificaciones.Data;
using Cosmos.Notificaciones.DTOs;
using Cosmos.Notificaciones.Models;
using Cosmos.Notificaciones.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Cosmos.Notificaciones.Repositories;

public class NotificacionRepository(NotificacionesDbContext db) : INotificacionRepository
{
    public async Task<bool> AgregarSiEsNuevaAsync(Notificacion n)
    {
        db.Notificaciones.Add(n);
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            db.Entry(n).State = EntityState.Detached;
            return false;
        }
    }

    public Task<List<Notificacion>> PendientesAsync(DateTime ahora, int maximo) => db.Notificaciones
        .Where(n => n.Estado == EstadoNotificacion.PENDIENTE && (n.ProximoIntento == null || n.ProximoIntento <= ahora))
        .OrderBy(n => n.IdNotificacion)
        .Take(maximo)
        .ToListAsync();

    public Task<Notificacion?> ObtenerAsync(int id) =>
        db.Notificaciones.AsNoTracking().FirstOrDefaultAsync(n => n.IdNotificacion == id);

    public async Task<(List<Notificacion> Items, int Total)> ListarAsync(FiltroNotificaciones f, Paginacion p)
    {
        var q = db.Notificaciones.AsNoTracking().AsQueryable();
        if (f.Estado is { } estado) q = q.Where(n => n.Estado == estado);
        if (!string.IsNullOrWhiteSpace(f.Tipo)) q = q.Where(n => n.TipoEvento == f.Tipo);
        if (f.IdReserva is { } idReserva) q = q.Where(n => n.IdReserva == idReserva);
        if (!string.IsNullOrWhiteSpace(f.Destinatario))
        {
            var d = f.Destinatario.Trim().ToLower();
            q = q.Where(n => n.Destinatario != null && n.Destinatario.Contains(d));
        }
        if (f.Desde is { } desde) q = q.Where(n => n.FechaRegistro >= desde.ToDateTime(TimeOnly.MinValue));
        if (f.Hasta is { } hasta) q = q.Where(n => n.FechaRegistro < hasta.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var total = await q.CountAsync();
        var items = await q.OrderByDescending(n => n.IdNotificacion).Skip(p.Saltar).Take(p.Tamano).ToListAsync();
        return (items, total);
    }

    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}
