using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Catalogo.Controllers;

[ApiController]
[Route("api/departamentos")]
[Authorize]
public class DepartamentosController(IDepartamentoService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<DepartamentoDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<DepartamentoDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<DepartamentoDto>> Crear(DepartamentoSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdDepartamento }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<DepartamentoDto>> Actualizar(int id, DepartamentoSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}

[ApiController]
[Route("api/ciudades")]
[Authorize]
public class CiudadesController(ICiudadService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<CiudadDto>>> Listar([FromQuery] int? idDepartamento) =>
        Ok(await service.ListarAsync(idDepartamento));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<CiudadDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<CiudadDto>> Crear(CiudadSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdCiudad }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<CiudadDto>> Actualizar(int id, CiudadSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}
