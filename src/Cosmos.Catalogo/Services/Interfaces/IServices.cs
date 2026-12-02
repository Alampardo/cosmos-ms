using Cosmos.Catalogo.DTOs;

namespace Cosmos.Catalogo.Services.Interfaces;

public interface IDepartamentoService
{
    Task<List<DepartamentoDto>> ListarAsync();
    Task<DepartamentoDto> ObtenerAsync(int id);
    Task<DepartamentoDto> CrearAsync(DepartamentoSaveDto dto);
    Task<DepartamentoDto> ActualizarAsync(int id, DepartamentoSaveDto dto);
    Task EliminarAsync(int id);
}

public interface ISucursalService
{
    Task<List<SucursalDto>> ListarAsync(bool soloActivas);
    Task<SucursalDto> ObtenerAsync(int id);
    Task<SucursalDto> CrearAsync(SucursalSaveDto dto);
    Task<SucursalDto> ActualizarAsync(int id, SucursalSaveDto dto);
}

public interface ICiudadService
{
    Task<List<CiudadDto>> ListarAsync(int? idDepartamento);
    Task<CiudadDto> ObtenerAsync(int id);
    Task<CiudadDto> CrearAsync(CiudadSaveDto dto);
    Task<CiudadDto> ActualizarAsync(int id, CiudadSaveDto dto);
    Task EliminarAsync(int id);
}

public interface IRutaService
{
    Task<List<RutaDto>> ListarAsync(int? idOrigen, int? idDestino);
    Task<RutaDto> ObtenerAsync(int id);
    Task<RutaDto> CrearAsync(RutaSaveDto dto);
    Task<RutaDto> ActualizarAsync(int id, RutaSaveDto dto);
    Task EliminarAsync(int id);
}

public interface IHorarioService
{
    Task<List<HorarioDto>> ListarAsync(int? idRuta);
    Task<HorarioDto> ObtenerAsync(int id);
    Task<HorarioDto> CrearAsync(HorarioSaveDto dto);
    Task<HorarioDto> ActualizarAsync(int id, HorarioSaveDto dto);
    Task EliminarAsync(int id);
}

public interface ITipoServicioService
{
    Task<List<TipoServicioDto>> ListarAsync();
    Task<TipoServicioDto> ObtenerAsync(int id);
    Task<TipoServicioDto> CrearAsync(TipoServicioSaveDto dto);
    Task<TipoServicioDto> ActualizarAsync(int id, TipoServicioSaveDto dto);
    Task EliminarAsync(int id);
}

public interface ITarifaService
{
    Task<List<TarifaDto>> ListarAsync(int? idRuta, int? idTipoServicio);
    Task<TarifaDto> ObtenerAsync(int id);
    /// <summary>Tarifa vigente en la fecha indicada (hoy si es null). Lo consume Ventas.</summary>
    Task<TarifaDto> ObtenerVigenteAsync(int idRuta, int idTipoServicio, DateOnly? fecha);
    Task<TarifaDto> CrearAsync(TarifaSaveDto dto);
    Task<TarifaDto> ActualizarAsync(int id, TarifaSaveDto dto);
    Task EliminarAsync(int id);
}

public interface IBusService
{
    Task<List<BusDto>> ListarAsync(int? idTipoServicio);
    Task<BusDto> ObtenerAsync(int id);
    Task<BusDto> CrearAsync(BusSaveDto dto);
    Task<BusDto> ActualizarAsync(int id, BusSaveDto dto);
    Task EliminarAsync(int id);

    /// <summary>Plano completo del bus con todos sus asientos. Lo consume Ventas.</summary>
    Task<PlanoDto> ObtenerPlanoAsync(int idBus);
    /// <summary>Crea o reemplaza el plano del bus.</summary>
    Task<PlanoDto> GuardarPlanoAsync(int idBus, PlanoSaveDto dto);
}
