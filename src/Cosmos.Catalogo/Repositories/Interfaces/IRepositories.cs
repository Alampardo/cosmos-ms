using Cosmos.Catalogo.Models;

namespace Cosmos.Catalogo.Repositories.Interfaces;

/// <summary>Operaciones comunes. Todos los repositorios comparten el DbContext del request.</summary>
public interface IRepository<T> where T : class
{
    Task AgregarAsync(T entidad);
    void Eliminar(T entidad);
    Task GuardarCambiosAsync();
}

public interface IDepartamentoRepository : IRepository<Departamento>
{
    Task<List<Departamento>> ListarAsync();
    Task<Departamento?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null);
    Task<bool> TieneCiudadesAsync(int id);
}

public interface ICiudadRepository : IRepository<Ciudad>
{
    Task<List<Ciudad>> ListarAsync(int? idDepartamento);
    Task<Ciudad?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteAsync(int idDepartamento, string nombre, int? excluirId = null);
    /// <summary>Qué la usa: "ruta" si es origen o destino de alguna, "sucursal" si alguna está en ella; null si nada.</summary>
    Task<string?> EnUsoAsync(int id);
}

public interface ISucursalRepository : IRepository<Sucursal>
{
    Task<List<Sucursal>> ListarAsync(bool soloActivas);
    Task<Sucursal?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null);
}

public interface IRutaRepository : IRepository<Ruta>
{
    Task<List<Ruta>> ListarAsync(int? idOrigen, int? idDestino);
    Task<Ruta?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteTramoAsync(int idOrigen, int idDestino, int? excluirId = null);
    Task<(int Horarios, int Tarifas)> ContarUsoAsync(int id);
}

public interface IHorarioRepository : IRepository<Horario>
{
    Task<List<Horario>> ListarAsync(int? idRuta);
    Task<Horario?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteSalidaAsync(int idRuta, TimeOnly horaSalida, int? excluirId = null);
}

public interface ITipoServicioRepository : IRepository<TipoServicio>
{
    Task<List<TipoServicio>> ListarAsync();
    Task<TipoServicio?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteNombreAsync(string nombre, int? excluirId = null);
    Task<(int Buses, int Tarifas)> ContarUsoAsync(int id);
}

public interface ITarifaRepository : IRepository<Tarifa>
{
    Task<List<Tarifa>> ListarAsync(int? idRuta, int? idTipoServicio);
    Task<Tarifa?> ObtenerPorIdAsync(int id);
    /// <summary>Tarifa cuyo período [desde, hasta] contiene la fecha.</summary>
    Task<Tarifa?> ObtenerVigenteAsync(int idRuta, int idTipoServicio, DateOnly fecha);
    Task<Tarifa?> BuscarSolapadaAsync(int idRuta, int idTipoServicio, DateOnly desde, DateOnly? hasta, int? excluirId = null);
}

public interface IBusRepository : IRepository<Bus>
{
    Task<List<Bus>> ListarAsync(int? idTipoServicio);
    /// <summary>Bus con su tipo de servicio y su plano (con asientos).</summary>
    Task<Bus?> ObtenerPorIdAsync(int id);
    Task<bool> ExisteNumeroInternoAsync(string numero, int? excluirId = null);
    Task<bool> ExistePlacaAsync(string placa, int? excluirId = null);
    void EliminarAsientos(IEnumerable<Asiento> asientos);
}
