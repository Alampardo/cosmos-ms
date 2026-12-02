using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Ventas.Controllers;

/// <summary>
/// Próximas salidas, PÚBLICO (sin JWT): las muestra la pantalla de ingreso para comprar sin cuenta.
/// Es la misma búsqueda del comprador: viajes programados con salida futura, los más próximos primero,
/// con su tarifa vigente y los asientos libres.
/// </summary>
[ApiController]
[Route("api/salidas")]
[AllowAnonymous]
public class SalidasController(IViajeService service, IViajeRepository viajes) : ControllerBase
{
    public const int MaxCantidad = 20;

    /// <summary>Filtros opcionales: idOrigen e idDestino (ciudades de Catálogo) y fecha (yyyy-MM-dd).</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ViajeDto>>> Proximas(
        [FromQuery] int? idOrigen, [FromQuery] int? idDestino, [FromQuery] DateOnly? fecha, [FromQuery] int? cantidad) =>
        Ok((await service.BuscarAsync(idOrigen, idDestino, fecha,
            Paginacion.Crear(1, Math.Clamp(cantidad ?? 8, 1, MaxCantidad)))).Items);

    /// <summary>Tramos con salidas próximas, para armar los selectores de origen y destino.</summary>
    [HttpGet("tramos")]
    public async Task<ActionResult<List<TramoDto>>> Tramos() =>
        Ok((await viajes.TramosConSalidasAsync(DateTime.Now))
            .Select(t => new TramoDto(t.IdOrigen, t.Origen, t.IdDestino, t.Destino))
            .OrderBy(t => t.Origen).ThenBy(t => t.Destino).ToList());
}

public record TramoDto(int IdOrigen, string Origen, int IdDestino, string Destino);
