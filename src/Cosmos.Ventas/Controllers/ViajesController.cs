using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Services;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Ventas.Controllers;

[ApiController]
[Route("api/viajes")]
[Authorize]
public class ViajesController(IViajeService service) : ControllerBase
{
    /// <summary>Programa un viaje (horario + bus + fecha) y copia el plano del bus desde Catálogo.</summary>
    [HttpPost, Authorize(Policy = Politicas.ProgramarViajes)]
    public async Task<ActionResult<ViajeDto>> Programar(ProgramarViajeDto dto)
    {
        var viaje = await service.ProgramarAsync(dto, UsuarioActual.Desde(User));
        return CreatedAtAction(nameof(Obtener), new { id = viaje.IdViaje }, viaje);
    }

    /// <summary>Viajes programados con salida futura. idOrigen/idDestino son ids de ciudad de Catálogo.</summary>
    [HttpGet]
    public async Task<ActionResult<List<ViajeDto>>> Buscar(
        [FromQuery] int? idOrigen, [FromQuery] int? idDestino, [FromQuery] DateOnly? fecha) =>
        Ok(await service.BuscarAsync(idOrigen, idDestino, fecha));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ViajeDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    /// <summary>Plano del viaje con el estado (LIBRE, RESERVADO, VENDIDO) de cada asiento.</summary>
    [HttpGet("{id:int}/asientos")]
    public async Task<ActionResult<PlanoViajeDto>> Asientos(int id) => Ok(await service.ObtenerPlanoAsync(id));
}
