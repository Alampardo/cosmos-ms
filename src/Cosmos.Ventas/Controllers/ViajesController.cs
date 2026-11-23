using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;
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

    /// <summary>
    /// Búsqueda del comprador: viajes programados con salida futura, con la tarifa vigente y los asientos
    /// libres. idOrigen/idDestino son ids de ciudad de Catálogo. Paginada en la base (tamano máx. 50).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<ViajeDto>>> Buscar(
        [FromQuery] int? idOrigen, [FromQuery] int? idDestino, [FromQuery] DateOnly? fecha,
        [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await service.BuscarAsync(idOrigen, idDestino, fecha, Paginacion.Crear(pagina, tamano)));

    /// <summary>Gestión de viajes (cualquier estado y fecha), con filtros. Paginada en la base.</summary>
    [HttpGet("gestion"), Authorize(Policy = Politicas.ProgramarViajes)]
    public async Task<ActionResult<PaginaDto<ViajeDto>>> Gestion(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] int? idRuta, [FromQuery] EstadoViaje? estado,
        [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await service.ListarAsync(desde, hasta, idRuta, estado, Paginacion.Crear(pagina, tamano)));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ViajeDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    /// <summary>Plano del viaje con el estado (LIBRE, RESERVADO, VENDIDO) de cada asiento.</summary>
    [HttpGet("{id:int}/asientos")]
    public async Task<ActionResult<PlanoViajeDto>> Asientos(int id) => Ok(await service.ObtenerPlanoAsync(id));
}
