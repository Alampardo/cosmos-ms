using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Catalogo.Controllers;

[ApiController]
[Route("api/rutas")]
[Authorize]
public class RutasController(IRutaService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<RutaDto>>> Listar([FromQuery] int? idOrigen, [FromQuery] int? idDestino) =>
        Ok(await service.ListarAsync(idOrigen, idDestino));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RutaDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<RutaDto>> Crear(RutaSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdRuta }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<RutaDto>> Actualizar(int id, RutaSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    /// <summary>Solo si la ruta no tiene horarios ni tarifas; si no, desactívela con PUT.</summary>
    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}

[ApiController]
[Route("api/horarios")]
[Authorize]
public class HorariosController(IHorarioService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<HorarioDto>>> Listar([FromQuery] int? idRuta) =>
        Ok(await service.ListarAsync(idRuta));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<HorarioDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<HorarioDto>> Crear(HorarioSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdHorario }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<HorarioDto>> Actualizar(int id, HorarioSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}

[ApiController]
[Route("api/tipos-servicio")]
[Authorize]
public class TiposServicioController(ITipoServicioService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<TipoServicioDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TipoServicioDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<TipoServicioDto>> Crear(TipoServicioSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdTipoServicio }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<TipoServicioDto>> Actualizar(int id, TipoServicioSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    /// <summary>Solo si ningún bus ni tarifa usa el tipo de servicio.</summary>
    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}

[ApiController]
[Route("api/tarifas")]
[Authorize]
public class TarifasController(ITarifaService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<TarifaDto>>> Listar([FromQuery] int? idRuta, [FromQuery] int? idTipoServicio) =>
        Ok(await service.ListarAsync(idRuta, idTipoServicio));

    /// <summary>
    /// [Para Ventas] Tarifa vigente de una ruta y tipo de servicio.
    /// fecha (yyyy-MM-dd) es opcional; por defecto, hoy. Sin JWT: Ventas la consulta también para las
    /// próximas salidas públicas (/api/salidas). El gateway no la publica sin token.
    /// </summary>
    [HttpGet("vigente"), AllowAnonymous]
    public async Task<ActionResult<TarifaDto>> Vigente(
        [FromQuery] int idRuta, [FromQuery] int idTipoServicio, [FromQuery] DateOnly? fecha) =>
        Ok(await service.ObtenerVigenteAsync(idRuta, idTipoServicio, fecha));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<TarifaDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<TarifaDto>> Crear(TarifaSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdTarifa }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<TarifaDto>> Actualizar(int id, TarifaSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}
