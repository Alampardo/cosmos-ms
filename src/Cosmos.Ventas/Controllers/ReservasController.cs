using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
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
    public async Task<ActionResult<VentaDto>> Confirmar(int id)
    {
        // El efectivo entra en una caja concreta: sin sucursal, la venta no se podría rendir ni reportar.
        if (string.IsNullOrWhiteSpace(UsuarioActual.Desde(User).Sucursal))
            throw new BadRequestException(
                "Su usuario no tiene sucursal asignada y no puede cobrar en efectivo. " +
                "Pida a un administrador que se la asigne en Seguridad > Usuarios y vuelva a iniciar sesión.");
        return Ok(await confirmacion.ConfirmarAsync(id));
    }
}

[ApiController]
[Route("api/ventas")]
[Authorize]
public class VentasController(IVentaService ventas) : ControllerBase
{
    /// <summary>
    /// Ventas propias (con VENTAS_VER, todas). Filtros: fecha de venta desde/hasta, estado y texto
    /// (documento o nombre del cliente, o código de boleto) e idCliente (las compras de un cliente, para su
    /// ficha en la gestión de clientes). Paginado en la base.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<VentaResumenDto>>> Listar(
        [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta, [FromQuery] EstadoVenta? estado, [FromQuery] string? q,
        [FromQuery] int? idCliente, [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await ventas.ListarAsync(desde, hasta, estado, q, Paginacion.Crear(pagina, tamano), UsuarioActual.Desde(User), idCliente));

    /// <summary>Venta con sus boletos. El vendedor ve las suyas; con VENTAS_VER, todas.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<VentaDto>> Obtener(int id) =>
        Ok(await ventas.ObtenerAsync(id, UsuarioActual.Desde(User)));

    /// <summary>
    /// Anula boletos de la venta (body {motivo, idBoletos?}; sin idBoletos, todos) y libera sus asientos.
    /// Solo antes de la salida del viaje. Si la venta se cobró por Pagos, publica venta.boletos-anulados
    /// y Pagos registra la devolución de esos boletos.
    /// </summary>
    [HttpPost("{id:int}/anular"), Authorize(Policy = Politicas.Anular)]
    public async Task<ActionResult<VentaDto>> Anular(int id, AnularDto dto) =>
        Ok(await ventas.AnularAsync(id, dto, UsuarioActual.Desde(User)));
}

[ApiController]
[Route("api/boletos")]
[Authorize]
public class BoletosController(IVentaService ventas) : ControllerBase
{
    /// <summary>
    /// Historial de boletos del usuario (los de sus compras), del viaje más reciente al más antiguo.
    /// proximos=true: solo viajes que todavía no salieron. Paginado en la base.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<BoletoHistorialDto>>> Historial(
        [FromQuery] EstadoBoleto? estado, [FromQuery] bool proximos, [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await ventas.ListarBoletosAsync(estado, proximos, Paginacion.Crear(pagina, tamano), UsuarioActual.Desde(User)));

    /// <summary>
    /// Traslada un boleto vigente a otro viaje de la misma ruta y tipo de servicio (body {idViaje, numeroAsiento,
    /// motivo}). Exige VENTAS_ANULAR, el mismo permiso que anular. Devuelve la venta con el boleto nuevo.
    /// </summary>
    [HttpPost("{id:int}/reprogramar"), Authorize(Policy = Politicas.Anular)]
    public async Task<ActionResult<VentaDto>> Reprogramar(int id, ReprogramarDto dto) =>
        Ok(await ventas.ReprogramarAsync(id, dto, UsuarioActual.Desde(User)));
}
