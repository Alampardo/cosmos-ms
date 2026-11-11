using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Catalogo.Controllers;

[ApiController]
[Route("api/buses")]
[Authorize]
public class BusesController(IBusService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<BusDto>>> Listar([FromQuery] int? idTipoServicio) =>
        Ok(await service.ListarAsync(idTipoServicio));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BusDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost, Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<BusDto>> Crear(BusSaveDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdBus }, creado);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<BusDto>> Actualizar(int id, BusSaveDto dto) =>
        Ok(await service.ActualizarAsync(id, dto));

    /// <summary>Baja lógica: marca el bus inactivo; nunca lo elimina. Se reactiva con PUT activo = true.</summary>
    [HttpDelete("{id:int}"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<IActionResult> Eliminar(int id)
    {
        await service.EliminarAsync(id);
        return NoContent();
    }

    /// <summary>[Para Ventas] Plano completo del bus con todos sus asientos.</summary>
    [HttpGet("{id:int}/plano")]
    public async Task<ActionResult<PlanoDto>> Plano(int id) => Ok(await service.ObtenerPlanoAsync(id));

    /// <summary>Crea o reemplaza el plano de asientos del bus.</summary>
    [HttpPut("{id:int}/plano"), Authorize(Policy = Politicas.GestionarCatalogo)]
    public async Task<ActionResult<PlanoDto>> GuardarPlano(int id, PlanoSaveDto dto) =>
        Ok(await service.GuardarPlanoAsync(id, dto));
}
