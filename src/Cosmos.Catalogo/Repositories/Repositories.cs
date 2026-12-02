using Cosmos.Catalogo.Data;
using Cosmos.Catalogo.Models;
using Cosmos.Catalogo.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace Cosmos.Catalogo.Repositories;

public abstract class RepositoryBase<T>(CatalogoDbContext db) : IRepository<T> where T : class
{
    protected CatalogoDbContext Db => db;
    public async Task AgregarAsync(T entidad) => await db.Set<T>().AddAsync(entidad);
    public void Eliminar(T entidad) => db.Set<T>().Remove(entidad);
    public Task GuardarCambiosAsync() => db.SaveChangesAsync();
}

public class DepartamentoRepository(CatalogoDbContext db) : RepositoryBase<Departamento>(db), IDepartamentoRepository
{
    public Task<List<Departamento>> ListarAsync() =>
        Db.Departamentos.AsNoTracking().OrderBy(d => d.Nombre).ToListAsync();

    public Task<Departamento?> ObtenerPorIdAsync(int id) =>
        Db.Departamentos.FirstOrDefaultAsync(d => d.IdDepartamento == id);

    public Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null) =>
        Db.Departamentos.AnyAsync(d => d.Nombre == nombre && d.IdDepartamento != excluirId);

    public Task<bool> TieneCiudadesAsync(int id) =>
        Db.Ciudades.AnyAsync(c => c.IdDepartamento == id);
}

public class CiudadRepository(CatalogoDbContext db) : RepositoryBase<Ciudad>(db), ICiudadRepository
{
    public Task<List<Ciudad>> ListarAsync(int? idDepartamento) =>
        Db.Ciudades.AsNoTracking().Include(c => c.Departamento)
          .Where(c => idDepartamento == null || c.IdDepartamento == idDepartamento)
          .OrderBy(c => c.Nombre).ToListAsync();

    public Task<Ciudad?> ObtenerPorIdAsync(int id) =>
        Db.Ciudades.Include(c => c.Departamento).FirstOrDefaultAsync(c => c.IdCiudad == id);

    public Task<bool> ExisteAsync(int idDepartamento, string nombre, int? excluirId = null) =>
        Db.Ciudades.AnyAsync(c => c.IdDepartamento == idDepartamento && c.Nombre == nombre && c.IdCiudad != excluirId);

    public async Task<string?> EnUsoAsync(int id) =>
        await Db.Rutas.AnyAsync(r => r.IdCiudadOrigen == id || r.IdCiudadDestino == id) ? "ruta"
        : await Db.Sucursales.AnyAsync(s => s.IdCiudad == id) ? "sucursal"
        : null;
}

public class SucursalRepository(CatalogoDbContext db) : RepositoryBase<Sucursal>(db), ISucursalRepository
{
    private IQueryable<Sucursal> ConCiudad() => Db.Sucursales.Include(s => s.Ciudad).ThenInclude(c => c.Departamento);

    public Task<List<Sucursal>> ListarAsync(bool soloActivas) =>
        ConCiudad().AsNoTracking().Where(s => !soloActivas || s.Activo).OrderBy(s => s.Nombre).ToListAsync();

    public Task<Sucursal?> ObtenerPorIdAsync(int id) => ConCiudad().FirstOrDefaultAsync(s => s.IdSucursal == id);

    public Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null) =>
        Db.Sucursales.AnyAsync(s => s.Nombre == nombre && s.IdSucursal != excluirId);
}

public class RutaRepository(CatalogoDbContext db) : RepositoryBase<Ruta>(db), IRutaRepository
{
    private IQueryable<Ruta> ConCiudades() =>
        Db.Rutas.Include(r => r.CiudadOrigen).Include(r => r.CiudadDestino).Include(r => r.Paradas);

    public Task<List<Ruta>> ListarAsync(int? idOrigen, int? idDestino) =>
        ConCiudades().AsNoTracking()
          .Where(r => (idOrigen == null || r.IdCiudadOrigen == idOrigen) &&
                      (idDestino == null || r.IdCiudadDestino == idDestino))
          .OrderBy(r => r.CiudadOrigen.Nombre).ThenBy(r => r.CiudadDestino.Nombre)
          .ToListAsync();

    public Task<Ruta?> ObtenerPorIdAsync(int id) =>
        ConCiudades().FirstOrDefaultAsync(r => r.IdRuta == id);

    public Task<bool> ExisteTramoAsync(int idOrigen, int idDestino, int? excluirId = null) =>
        Db.Rutas.AnyAsync(r => r.IdCiudadOrigen == idOrigen && r.IdCiudadDestino == idDestino && r.IdRuta != excluirId);

    public async Task<(int Horarios, int Tarifas)> ContarUsoAsync(int id) =>
        (await Db.Horarios.CountAsync(h => h.IdRuta == id),
         await Db.Tarifas.CountAsync(t => t.IdRuta == id));
}

public class HorarioRepository(CatalogoDbContext db) : RepositoryBase<Horario>(db), IHorarioRepository
{
    private IQueryable<Horario> ConRuta() => Db.Horarios
        .Include(h => h.Ruta).ThenInclude(r => r.CiudadOrigen)
        .Include(h => h.Ruta).ThenInclude(r => r.CiudadDestino);

    public Task<List<Horario>> ListarAsync(int? idRuta) =>
        ConRuta().AsNoTracking()
          .Where(h => idRuta == null || h.IdRuta == idRuta)
          .OrderBy(h => h.IdRuta).ThenBy(h => h.HoraSalida)
          .ToListAsync();

    public Task<Horario?> ObtenerPorIdAsync(int id) =>
        ConRuta().FirstOrDefaultAsync(h => h.IdHorario == id);

    public Task<bool> ExisteSalidaAsync(int idRuta, TimeOnly horaSalida, int? excluirId = null) =>
        Db.Horarios.AnyAsync(h => h.IdRuta == idRuta && h.HoraSalida == horaSalida && h.IdHorario != excluirId);
}

public class TipoServicioRepository(CatalogoDbContext db) : RepositoryBase<TipoServicio>(db), ITipoServicioRepository
{
    public Task<List<TipoServicio>> ListarAsync() =>
        Db.TiposServicio.AsNoTracking().OrderBy(t => t.IdTipoServicio).ToListAsync();

    public Task<TipoServicio?> ObtenerPorIdAsync(int id) =>
        Db.TiposServicio.FirstOrDefaultAsync(t => t.IdTipoServicio == id);

    public Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null) =>
        Db.TiposServicio.AnyAsync(t => t.Nombre == nombre && t.IdTipoServicio != excluirId);

    public async Task<(int Buses, int Tarifas)> ContarUsoAsync(int id) =>
        (await Db.Buses.CountAsync(b => b.IdTipoServicio == id),
         await Db.Tarifas.CountAsync(t => t.IdTipoServicio == id));
}

public class TarifaRepository(CatalogoDbContext db) : RepositoryBase<Tarifa>(db), ITarifaRepository
{
    private IQueryable<Tarifa> Completa() => Db.Tarifas
        .Include(t => t.TipoServicio)
        .Include(t => t.Ruta).ThenInclude(r => r.CiudadOrigen)
        .Include(t => t.Ruta).ThenInclude(r => r.CiudadDestino);

    public Task<List<Tarifa>> ListarAsync(int? idRuta, int? idTipoServicio) =>
        Completa().AsNoTracking()
          .Where(t => (idRuta == null || t.IdRuta == idRuta) &&
                      (idTipoServicio == null || t.IdTipoServicio == idTipoServicio))
          .OrderBy(t => t.IdRuta).ThenBy(t => t.IdTipoServicio).ThenByDescending(t => t.VigenteDesde)
          .ToListAsync();

    public Task<Tarifa?> ObtenerPorIdAsync(int id) =>
        Completa().FirstOrDefaultAsync(t => t.IdTarifa == id);

    public Task<Tarifa?> ObtenerVigenteAsync(int idRuta, int idTipoServicio, DateOnly fecha) =>
        Completa().AsNoTracking()
          .Where(t => t.IdRuta == idRuta && t.IdTipoServicio == idTipoServicio &&
                      t.VigenteDesde <= fecha && (t.VigenteHasta == null || t.VigenteHasta >= fecha))
          .OrderByDescending(t => t.VigenteDesde)
          .FirstOrDefaultAsync();

    // Dos períodos [a1, b1] y [a2, b2] se solapan si a1 <= b2 y a2 <= b1 (null = infinito).
    public Task<Tarifa?> BuscarSolapadaAsync(int idRuta, int idTipoServicio, DateOnly desde, DateOnly? hasta, int? excluirId = null) =>
        Db.Tarifas.AsNoTracking()
          .Where(t => t.IdRuta == idRuta && t.IdTipoServicio == idTipoServicio && t.IdTarifa != excluirId &&
                      (hasta == null || t.VigenteDesde <= hasta) &&
                      (t.VigenteHasta == null || desde <= t.VigenteHasta))
          .FirstOrDefaultAsync();
}

public class BusRepository(CatalogoDbContext db) : RepositoryBase<Bus>(db), IBusRepository
{
    public Task<List<Bus>> ListarAsync(int? idTipoServicio) =>
        Db.Buses.AsNoTracking()
          .Include(b => b.TipoServicio)
          .Include(b => b.Plano).ThenInclude(p => p!.Asientos)
          .Where(b => idTipoServicio == null || b.IdTipoServicio == idTipoServicio)
          .OrderBy(b => b.NumeroInterno)
          .AsSplitQuery()
          .ToListAsync();

    public Task<Bus?> ObtenerPorIdAsync(int id) =>
        Db.Buses
          .Include(b => b.TipoServicio)
          .Include(b => b.Plano).ThenInclude(p => p!.Asientos)
          .AsSplitQuery()
          .FirstOrDefaultAsync(b => b.IdBus == id);

    public Task<bool> ExisteNumeroInternoAsync(string numero, int? excluirId = null) =>
        Db.Buses.AnyAsync(b => b.NumeroInterno == numero && b.IdBus != excluirId);

    public Task<bool> ExistePlacaAsync(string placa, int? excluirId = null) =>
        Db.Buses.AnyAsync(b => b.Placa == placa && b.IdBus != excluirId);

    public void EliminarAsientos(IEnumerable<Asiento> asientos) => Db.Asientos.RemoveRange(asientos);
}
