using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Seguridad.Controllers;

[ApiController]
[Route("api/permisos")]
[Authorize(Policy = Politicas.GestionarSeguridad)]
public class PermisosController(IPermisoService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<PermisoDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<PermisoDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost]
    public async Task<ActionResult<PermisoDto>> Crear(PermisoSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdPermiso }, creado);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<PermisoDto>> Actualizar(int id, PermisoSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}
