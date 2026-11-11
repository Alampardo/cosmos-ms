using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Seguridad.Controllers;

[ApiController]
[Route("api/roles")]
[Authorize(Policy = Politicas.GestionarSeguridad)]
public class RolesController(IRolService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<RolDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<RolDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost]
    public async Task<ActionResult<RolDto>> Crear(RolCreateDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdRol }, creado);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<RolDto>> Actualizar(int id, RolUpdateDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    /// <summary>Reemplaza los permisos del rol por los indicados.</summary>
    [HttpPut("{id:int}/permisos")]
    public async Task<ActionResult<RolDto>> AsignarPermisos(int id, AsignarPermisosDto dto) =>
        Ok(await service.AsignarPermisosAsync(id, dto));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }
}
