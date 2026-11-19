using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Services;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Ventas.Controllers;

[ApiController]
[Route("api/reservas")]
[Authorize]
public class ReservasController(IReservaService reservas, IConfirmacionVentaService confirmacion) : ControllerBase
{
    /// <summary>Paso 1: reserva uno o varios asientos (bloqueo de 15 minutos).</summary>
    [HttpPost, Authorize(Policy = Politicas.Vender)]
    public async Task<ActionResult<ReservaDto>> Crear(CrearReservaDto dto)
    {
        var reserva = await reservas.CrearAsync(dto, UsuarioActual.Desde(User));
        return CreatedAtAction(nameof(Obtener), new { id = reserva.IdReserva }, reserva);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ReservaDto>> Obtener(int id) =>
        Ok(await reservas.ObtenerAsync(id, UsuarioActual.Desde(User)));

    /// <summary>Cancela una reserva pendiente y libera sus asientos.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Cancelar(int id)
    {
        await reservas.CancelarAsync(id, UsuarioActual.Desde(User));
        return NoContent();
    }

    /// <summary>
    /// Paso 2 (confirmación directa, venta en ventanilla con efectivo): emite la venta y los boletos.
    /// La venta en línea no usa este endpoint: la confirma el evento pago.confirmado de Cosmos.Pagos.
    /// </summary>
    [HttpPost("{id:int}/confirmar"), Authorize(Policy = Politicas.ConfirmarDirecto)]
    public async Task<ActionResult<VentaDto>> Confirmar(int id) =>
        Ok(await confirmacion.ConfirmarAsync(id));
}

[ApiController]
[Route("api/ventas")]
[Authorize]
public class VentasController(IVentaService ventas) : ControllerBase
{
    /// <summary>Venta con sus boletos. El vendedor ve las suyas; con VENTAS_VER, todas.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<VentaDto>> Obtener(int id) =>
        Ok(await ventas.ObtenerAsync(id, UsuarioActual.Desde(User)));

    /// <summary>
    /// Anula boletos de la venta (body opcional {idBoletos}; sin él, todos) y libera sus asientos.
    /// Solo antes de la salida del viaje. Si la venta se cobró por Pagos, publica venta.boletos-anulados
    /// y Pagos registra la devolución de esos boletos.
    /// </summary>
    [HttpPost("{id:int}/anular"), Authorize(Policy = Politicas.Anular)]
    public async Task<ActionResult<VentaDto>> Anular(int id, [FromBody] AnularDto? dto) =>
        Ok(await ventas.AnularAsync(id, dto ?? new AnularDto(), UsuarioActual.Desde(User)));
}
