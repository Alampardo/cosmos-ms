using Cosmos.Ventas.Data;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cosmos.Ventas.Repositories;

public class UnitOfWork(VentasDbContext db) : IUnitOfWork
{
    public Task<IDbContextTransaction> IniciarTransaccionAsync() => db.Database.BeginTransactionAsync();
    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}

public class ViajeRepository(VentasDbContext db) : IViajeRepository
{
    public async Task AgregarAsync(Viaje viaje) => await db.Viajes.AddAsync(viaje);

    public Task<Viaje?> ObtenerPorIdAsync(int id) => db.Viajes.FirstOrDefaultAsync(v => v.IdViaje == id);

    // Libre = LIBRE, o RESERVADO por una reserva que ya venciÃ³ (aunque el proceso de limpieza no haya pasado).
    private IQueryable<ViajeConConteo> ConConteo(IQueryable<Viaje> q, DateTime ahora) => q.Select(v => new ViajeConConteo(
        v,
        v.Asientos.Count,
        v.Asientos.Count(a => a.Estado == EstadoAsiento.LIBRE ||
                              (a.Estado == EstadoAsiento.RESERVADO && a.Reserva!.Estado == EstadoReserva.PENDIENTE &&
                               a.Reserva.ExpiraEn <= ahora))));

    public Task<ViajeConConteo?> ObtenerConConteoAsync(int id, DateTime ahora) =>
        ConConteo(db.Viajes.AsNoTracking().Where(v => v.IdViaje == id), ahora).FirstOrDefaultAsync();

    public async Task<List<(int IdOrigen, string Origen, int IdDestino, string Destino)>> TramosConSalidasAsync(DateTime ahora) =>
        (await db.Viajes.AsNoTracking()
            .Where(v => v.Estado == EstadoViaje.PROGRAMADO && v.FechaHoraSalida > ahora)
            .Select(v => new { v.IdCiudadOrigen, v.Origen, v.IdCiudadDestino, v.Destino })
            .Distinct()
            .ToListAsync())
        .Select(t => (t.IdCiudadOrigen, t.Origen, t.IdCiudadDestino, t.Destino))
        .ToList();

    public async Task<(List<ViajeConConteo> Items, int Total)> BuscarAsync(
        int? idOrigen, int? idDestino, DateOnly? fecha, DateTime ahora, Paginacion p)
    {
        var q = db.Viajes.AsNoTracking()
            .Where(v => v.Estado == EstadoViaje.PROGRAMADO && v.FechaHoraSalida > ahora &&
                        (idOrigen == null || v.IdCiudadOrigen == idOrigen) &&
                        (idDestino == null || v.IdCiudadDestino == idDestino) &&
                        (fecha == null || v.FechaSalida == fecha));
        var total = await q.CountAsync();
        var items = await ConConteo(q.OrderBy(v => v.FechaHoraSalida).ThenBy(v => v.IdViaje).Skip(p.Saltar).Take(p.Tamano), ahora)
            .ToListAsync();
        return (items, total);
    }

    public async Task<(List<ViajeConConteo> Items, int Total)> ListarAsync(
        DateOnly? desde, DateOnly? hasta, int? idRuta, EstadoViaje? estado, DateTime ahora, Paginacion p)
    {
        var q = db.Viajes.AsNoTracking()
            .Where(v => (desde == null || v.FechaSalida >= desde) &&
                        (hasta == null || v.FechaSalida <= hasta) &&
                        (idRuta == null || v.IdRuta == idRuta) &&
                        (estado == null || v.Estado == estado));
        var total = await q.CountAsync();
        var items = await ConConteo(q.OrderBy(v => v.FechaHoraSalida).ThenBy(v => v.IdViaje).Skip(p.Saltar).Take(p.Tamano), ahora)
            .ToListAsync();
        return (items, total);
    }

    public Task<bool> ExisteHorarioFechaAsync(int idHorario, DateOnly fecha) =>
        db.Viajes.AnyAsync(v => v.IdHorario == idHorario && v.FechaSalida == fecha);

    public Task<Viaje?> BuscarSolapadoDelBusAsync(int idBus, DateTime salida, DateTime llegada) =>
        db.Viajes.AsNoTracking().FirstOrDefaultAsync(v =>
            v.IdBus == idBus && v.Estado != EstadoViaje.CANCELADO &&
            v.FechaHoraSalida < llegada && salida < v.FechaHoraLlegada);

    public Task<List<ViajeAsiento>> ListarAsientosAsync(int idViaje) =>
        db.ViajeAsientos.AsNoTracking().Where(a => a.IdViaje == idViaje).OrderBy(a => a.Numero).ToListAsync();

    public Task<List<ViajeAsiento>> BloquearAsientosAsync(int idViaje, IReadOnlyCollection<short> numeros)
    {
        // ParÃ¡metros {0}, {1}, ... -> nunca se concatena texto del usuario en el SQL.
        var marcadores = string.Join(", ", numeros.Select((_, i) => $"{{{i + 1}}}"));
        object[] valores = [idViaje, .. numeros.Cast<object>()];
        return db.ViajeAsientos
            .FromSqlRaw($"SELECT * FROM viaje_asiento WHERE id_viaje = {{0}} AND numero IN ({marcadores}) " +
                        "ORDER BY numero FOR UPDATE", valores)
            .ToListAsync();
    }

    public Task<List<ViajeAsiento>> BloquearAsientosPorIdAsync(IReadOnlyCollection<int> ids)
    {
        var marcadores = string.Join(", ", ids.Select((_, i) => $"{{{i}}}"));
        return db.ViajeAsientos
            .FromSqlRaw($"SELECT * FROM viaje_asiento WHERE id_viaje_asiento IN ({marcadores}) " +
                        "ORDER BY id_viaje_asiento FOR UPDATE", ids.Cast<object>().ToArray())
            .ToListAsync();
    }
}

public class ReservaRepository(VentasDbContext db) : IReservaRepository
{
    public async Task AgregarAsync(Reserva reserva) => await db.Reservas.AddAsync(reserva);

    public Task<Reserva?> ObtenerCompletaAsync(int id) => db.Reservas.AsNoTracking()
        .Include(r => r.Viaje)
        .Include(r => r.Cliente)
        .Include(r => r.Detalle).ThenInclude(d => d.Pasajero)
        .AsSplitQuery()
        .FirstOrDefaultAsync(r => r.IdReserva == id);

    // ToListAsync (no FirstOrDefault): asÃ­ EF ejecuta el SQL tal cual, sin envolverlo en una subconsulta.
    public async Task<Reserva?> BloquearAsync(int id) => (await db.Reservas
        .FromSqlInterpolated($"SELECT * FROM reserva WHERE id_reserva = {id} FOR UPDATE")
        .ToListAsync()).FirstOrDefault();

    public Task<List<Reserva>> BloquearVencidasAsync(DateTime ahora, int? idViaje) => db.Reservas
        .FromSqlInterpolated($@"SELECT * FROM reserva
                                WHERE estado = 'PENDIENTE' AND expira_en <= {ahora}
                                  AND ({idViaje} IS NULL OR id_viaje = {idViaje})
                                ORDER BY id_reserva FOR UPDATE")
        .ToListAsync();

    public Task<int?> PendienteDelUsuarioAsync(int idUsuario, DateTime ahora) => db.Reservas
        .Where(r => r.IdUsuario == idUsuario && r.Estado == EstadoReserva.PENDIENTE && r.ExpiraEn > ahora)
        .Select(r => (int?)r.IdReserva)
        .FirstOrDefaultAsync();

    public Task<List<ReservaAsiento>> ObtenerDetalleAsync(int idReserva) => db.ReservaAsientos
        .Include(d => d.Pasajero)
        .Where(d => d.IdReserva == idReserva)
        .OrderBy(d => d.NumeroAsiento)
        .ToListAsync();

    public Task<Dictionary<int, Reserva>> ObtenerPorIdsAsync(IEnumerable<int> ids)
    {
        var lista = ids.Distinct().ToList();
        return db.Reservas.AsNoTracking().Where(r => lista.Contains(r.IdReserva)).ToDictionaryAsync(r => r.IdReserva);
    }

    public async Task<List<string>> DocumentosOcupadosAsync(int idViaje, IReadOnlyCollection<string> documentos, DateTime ahora)
    {
        var conBoleto = await db.Boletos
            .Where(b => b.IdViaje == idViaje && b.Estado == EstadoBoleto.VIGENTE && documentos.Contains(b.Pasajero.Documento))
            .Select(b => b.Pasajero.Documento).ToListAsync();
        var conReserva = await db.ReservaAsientos
            .Where(d => d.Reserva.IdViaje == idViaje && d.Reserva.Estado == EstadoReserva.PENDIENTE &&
                        d.Reserva.ExpiraEn > ahora && documentos.Contains(d.Pasajero.Documento))
            .Select(d => d.Pasajero.Documento).ToListAsync();
        return conBoleto.Concat(conReserva).Distinct().ToList();
    }
}

/// <summary>
/// Alta o actualizaciÃ³n por documento con INSERT ... ON DUPLICATE KEY UPDATE: si dos
/// reservas registran a la misma persona a la vez, ninguna falla por clave duplicada.
/// </summary>
public class PersonaRepository(VentasDbContext db) : IPersonaRepository
{
    public async Task<int> GuardarClienteAsync(Cliente c, bool actualizarExistente)
    {
        if (actualizarExistente)
            await db.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO cliente (documento, nombres, apellidos, telefono, email, fecha_registro)
                VALUES ({c.Documento}, {c.Nombres}, {c.Apellidos}, {c.Telefono}, {c.Email}, {DateTime.Now})
                ON DUPLICATE KEY UPDATE nombres = VALUES(nombres), apellidos = VALUES(apellidos),
                    telefono = COALESCE(VALUES(telefono), telefono), email = COALESCE(VALUES(email), email)");
        else
            // Lo registrado manda: el nombre no cambia y el contacto solo se completa si estaba vacío.
            await db.Database.ExecuteSqlInterpolatedAsync($@"
                INSERT INTO cliente (documento, nombres, apellidos, telefono, email, fecha_registro)
                VALUES ({c.Documento}, {c.Nombres}, {c.Apellidos}, {c.Telefono}, {c.Email}, {DateTime.Now})
                ON DUPLICATE KEY UPDATE telefono = COALESCE(telefono, VALUES(telefono)), email = COALESCE(email, VALUES(email))");
        return await db.Clientes.Where(x => x.Documento == c.Documento).Select(x => x.IdCliente).SingleAsync();
    }

    public async Task<int> GuardarPasajeroAsync(Pasajero p)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO pasajero (documento, nombres, apellidos, fecha_nacimiento, telefono)
            VALUES ({p.Documento}, {p.Nombres}, {p.Apellidos}, {p.FechaNacimiento}, {p.Telefono})
            ON DUPLICATE KEY UPDATE nombres = VALUES(nombres), apellidos = VALUES(apellidos),
                fecha_nacimiento = COALESCE(VALUES(fecha_nacimiento), fecha_nacimiento),
                telefono = COALESCE(VALUES(telefono), telefono)");
        return await db.Pasajeros.Where(x => x.Documento == p.Documento).Select(x => x.IdPasajero).SingleAsync();
    }
}

public class ClienteRepository(VentasDbContext db) : IClienteRepository
{
    /// <summary>Ficha con el resumen de compras calculado en la base (subconsultas por cliente).</summary>
    private IQueryable<ClienteFichaDto> Fichas(IQueryable<Cliente> q) => q.Select(c => new ClienteFichaDto(
        c.IdCliente, c.Documento, c.Nombres, c.Apellidos, c.Telefono, c.Email, c.FechaNacimiento, c.FechaRegistro,
        db.Ventas.Count(v => v.IdCliente == c.IdCliente),
        db.Ventas.Where(v => v.IdCliente == c.IdCliente && v.Estado == EstadoVenta.CONFIRMADA).Sum(v => (decimal?)v.Total) ?? 0,
        db.Ventas.Where(v => v.IdCliente == c.IdCliente).Max(v => (DateTime?)v.Fecha),
        !db.Reservas.Any(r => r.IdCliente == c.IdCliente)));

    public async Task<PaginaDto<ClienteFichaDto>> ListarAsync(string? texto, string? documento, Paginacion p)
    {
        var t = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
        var d = string.IsNullOrWhiteSpace(documento) ? null : documento.Trim();
        var q = db.Clientes.AsNoTracking()
            .Where(c => (d == null || c.Documento == d) &&
                        (t == null || c.Documento.Contains(t) || c.Nombres.Contains(t) || c.Apellidos.Contains(t) ||
                         (c.Nombres + " " + c.Apellidos).Contains(t) ||
                         (c.Telefono != null && c.Telefono.Contains(t)) || (c.Email != null && c.Email.Contains(t))));
        var total = await q.CountAsync();
        var items = await Fichas(q.OrderBy(c => c.Apellidos).ThenBy(c => c.Nombres).ThenBy(c => c.IdCliente)
            .Skip(p.Saltar).Take(p.Tamano)).ToListAsync();
        return new PaginaDto<ClienteFichaDto>(items, total, p.Pagina, p.Tamano);
    }

    public Task<ClienteFichaDto?> ObtenerFichaAsync(int id) =>
        Fichas(db.Clientes.AsNoTracking().Where(c => c.IdCliente == id)).FirstOrDefaultAsync();

    public Task<Cliente?> ObtenerAsync(int id) => db.Clientes.FirstOrDefaultAsync(c => c.IdCliente == id);

    public Task<bool> ExisteDocumentoAsync(string documento, int? excluirId = null) =>
        db.Clientes.AnyAsync(c => c.Documento == documento && c.IdCliente != excluirId);

    public Task<bool> TieneReservasAsync(int id) => db.Reservas.AnyAsync(r => r.IdCliente == id);

    public void Agregar(Cliente cliente) => db.Clientes.Add(cliente);
    public void Eliminar(Cliente cliente) => db.Clientes.Remove(cliente);
    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}

public class VentaRepository(VentasDbContext db) : IVentaRepository
{
    public async Task AgregarAsync(Venta venta) => await db.Ventas.AddAsync(venta);

    public Task<Venta?> ObtenerCompletaAsync(int id) => db.Ventas.AsNoTracking()
        .Include(v => v.Viaje)
        .Include(v => v.Cliente)
        .Include(v => v.Boletos).ThenInclude(b => b.Pasajero)
        .Include(v => v.Boletos).ThenInclude(b => b.ViajeAsiento).ThenInclude(a => a.Viaje)
        .AsSplitQuery()
        .FirstOrDefaultAsync(v => v.IdVenta == id);

    public Task<Cliente?> ObtenerClienteAsync(int idCliente) =>
        db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.IdCliente == idCliente);

    public Task<Venta?> ObtenerPorReservaAsync(int idReserva) =>
        db.Ventas.AsNoTracking().FirstOrDefaultAsync(v => v.IdReserva == idReserva);

    public Task<int?> ObtenerIdPorReservaAsync(int idReserva) =>
        db.Ventas.Where(v => v.IdReserva == idReserva).Select(v => (int?)v.IdVenta).FirstOrDefaultAsync();

    public async Task<Venta?> BloquearAsync(int id) => (await db.Ventas
        .FromSqlInterpolated($"SELECT * FROM venta WHERE id_venta = {id} FOR UPDATE")
        .ToListAsync()).FirstOrDefault();

    public Task<List<Boleto>> ObtenerBoletosAsync(int idVenta) =>
        db.Boletos.Where(b => b.IdVenta == idVenta).OrderBy(b => b.NumeroAsiento).ToListAsync();

    public Task<int?> ObtenerIdVentaDeBoletoAsync(int idBoleto) =>
        db.Boletos.Where(b => b.IdBoleto == idBoleto).Select(b => (int?)b.IdVenta).FirstOrDefaultAsync();

    public Task<Boleto?> ObtenerBoletoAsync(int idBoleto) =>
        db.Boletos.FirstOrDefaultAsync(b => b.IdBoleto == idBoleto);

    public Task<bool> PasajeroTieneBoletoVigenteAsync(int idViaje, int idPasajero) =>
        db.Boletos.AnyAsync(b => b.IdViaje == idViaje && b.IdPasajero == idPasajero && b.Estado == EstadoBoleto.VIGENTE);

    public async Task<PaginaDto<VentaResumenDto>> ListarAsync(
        int? idUsuario, DateOnly? desde, DateOnly? hasta, EstadoVenta? estado, string? texto, Paginacion p, int? idCliente = null)
    {
        var desdeF = desde?.ToDateTime(TimeOnly.MinValue);
        var hastaF = hasta?.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var t = string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
        var q = db.Ventas.AsNoTracking()
            .Where(v => (idUsuario == null || v.IdUsuarioVendedor == idUsuario) &&
                        (idCliente == null || v.IdCliente == idCliente) &&
                        (desdeF == null || v.Fecha >= desdeF) &&
                        (hastaF == null || v.Fecha < hastaF) &&
                        (estado == null || v.Estado == estado) &&
                        (t == null || v.Cliente.Documento.Contains(t) || v.Cliente.Nombres.Contains(t) ||
                         v.Cliente.Apellidos.Contains(t) || v.Boletos.Any(b => b.Codigo.Contains(t))));
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(v => v.Fecha).ThenByDescending(v => v.IdVenta)
            .Skip(p.Saltar).Take(p.Tamano)
            .Select(v => new VentaResumenDto(
                v.IdVenta, v.IdReserva, v.Fecha, v.Cliente.Documento, v.Cliente.Nombres + " " + v.Cliente.Apellidos,
                v.IdViaje, v.Viaje.Origen, v.Viaje.Destino, v.Viaje.FechaHoraSalida,
                v.Boletos.Count, v.Boletos.Count(b => b.Estado == EstadoBoleto.VIGENTE),
                v.Total, v.Estado, v.OrigenConfirmacion, v.UsernameVendedor))
            .ToListAsync();
        return new PaginaDto<VentaResumenDto>(items, total, p.Pagina, p.Tamano);
    }

    public async Task<PaginaDto<BoletoHistorialDto>> ListarBoletosAsync(int idUsuario, EstadoBoleto? estado, bool soloProximos, DateTime ahora, Paginacion p)
    {
        var q = db.Boletos.AsNoTracking()
            .Where(b => b.Venta.IdUsuarioVendedor == idUsuario &&
                        (estado == null || b.Estado == estado) &&
                        (!soloProximos || b.ViajeAsiento.Viaje.FechaHoraSalida > ahora));
        var total = await q.CountAsync();
        // El viaje es el del boleto (asiento), no el de la venta: un boleto reprogramado está en otro viaje.
        var items = await q.OrderByDescending(b => b.ViajeAsiento.Viaje.FechaHoraSalida).ThenBy(b => b.NumeroAsiento)
            .Skip(p.Saltar).Take(p.Tamano)
            .Select(b => new BoletoHistorialDto(
                b.IdBoleto, b.Codigo, b.IdVenta, b.Venta.Fecha, b.ViajeAsiento.Viaje.Origen, b.ViajeAsiento.Viaje.Destino,
                b.ViajeAsiento.Viaje.FechaHoraSalida, b.ViajeAsiento.Viaje.TipoServicio, b.NumeroAsiento,
                new PersonaResumenDto(b.Pasajero.Documento, b.Pasajero.Nombres, b.Pasajero.Apellidos),
                b.Precio, b.Estado))
            .ToListAsync();
        return new PaginaDto<BoletoHistorialDto>(items, total, p.Pagina, p.Tamano);
    }
}
