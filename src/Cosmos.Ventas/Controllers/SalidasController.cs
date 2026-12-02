using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Services;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Ventas.Controllers;

/// <summary>
/// Próximas salidas, PÚBLICO (sin JWT): las muestra la pantalla de ingreso para comprar sin cuenta.
/// Es la misma búsqueda del comprador sin filtros: viajes programados con salida futura, los más
/// próximos primero, con su tarifa vigente y los asientos libres.
/// </summary>
[ApiController]
[Route("api/salidas")]
[AllowAnonymous]
public class SalidasController(IViajeService service) : ControllerBase
{
    public const int MaxCantidad = 20;

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ViajeDto>>> Proximas([FromQuery] int? cantidad) =>
        Ok((await service.BuscarAsync(null, null, null,
            Paginacion.Crear(1, Math.Clamp(cantidad ?? 8, 1, MaxCantidad)))).Items);
}
