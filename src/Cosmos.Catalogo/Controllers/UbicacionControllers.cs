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

/// <summary>
/// Sucursales de venta. Cualquier usuario autenticado las lista (el formulario de usuarios las ofrece);
/// solo CATALOGO_GESTIONAR las crea o edita. No hay DELETE: se desactivan (activo = false).
/// </summary>
[ApiController]
[Route("api/sucursales")]
[Authorize]
public class SucursalesController(ISucursalService service) : ControllerBase
{
    /// <param name="soloActivas">true = solo las que se pueden asignar a un usuario.</param>
    [HttpGet]
    public async Task<ActionResult<List<SucursalDto>>> Listar([FromQuery] bool soloActivas = false) =>
        Ok(await service.ListarAsync(soloActivas));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<SucursalDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<SucursalDto>> Crear(SucursalSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdSucursal }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<SucursalDto>> Actualizar(int id, SucursalSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));
}
