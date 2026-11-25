using Cosmos.Pagos.DTOs;
using Cosmos.Pagos.Models;
using Cosmos.Pagos.Services;
using Cosmos.Pagos.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Pagos.Controllers;

public static class Politicas
{
    /// <summary>Pedir el cobro de una reserva: PAGOS_REGISTRAR (vendedores y pasajeros).</summary>
    public const string RegistrarPago = "RegistrarPago";
    /// <summary>Ver pagos ajenos y gestionar devoluciones: PAGOS_GESTIONAR.</summary>
    public const string GestionarPagos = "GestionarPagos";
}

[ApiController]
[Route("api/pagos")]
[Authorize]
public class PagosController(IPagoService pagos) : ControllerBase
{
    /// <summary>
    /// Pide el cobro de una reserva. Body: solo {idReserva}; el monto lo consulta Pagos a Ventas.
    /// Responde con el QR. Si la reserva ya tenía un cobro pendiente, devuelve ese (200).
    /// </summary>
    [HttpPost, Authorize(Policy = Politicas.RegistrarPago)]
    public async Task<ActionResult<PagoDto>> Crear(CrearPagoDto dto)
    {
        var (pago, creado) = await pagos.CrearAsync(dto, UsuarioActual.Desde(User));
        return creado ? CreatedAtAction(nameof(Obtener), new { id = pago.IdPago }, pago) : Ok(pago);
    }

    /// <summary>
    /// Estado del pago (el frontend lo consulta cada pocos segundos). Mientras espera a la pasarela,
    /// verifica con ella antes de responder. Estados finales: CONFIRMADO, RECHAZADO, VENCIDO, DEVUELTO.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<PagoDto>> Obtener(int id) =>
        Ok(await pagos.ObtenerAsync(id, UsuarioActual.Desde(User)));

    /// <summary>Pagos propios (con PAGOS_GESTIONAR, de todos), filtrables por reserva y estado.</summary>
    [HttpGet]
    public async Task<ActionResult<List<PagoDto>>> Listar([FromQuery] int? idReserva, [FromQuery] EstadoPago? estado) =>
        Ok(await pagos.ListarAsync(idReserva, estado, UsuarioActual.Desde(User)));
}

[ApiController]
[Route("api/devoluciones")]
[Authorize(Policy = Politicas.GestionarPagos)]
public class DevolucionesController(IDevolucionService devoluciones) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<DevolucionDto>>> Listar([FromQuery] EstadoDevolucion? estado, [FromQuery] int? idPago) =>
        Ok(await devoluciones.ListarAsync(estado, idPago));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<DevolucionDto>> Obtener(int id) => Ok(await devoluciones.ObtenerAsync(id));

    /// <summary>Marca la devolución como PROCESADA (el dinero ya se reintegró).</summary>
    [HttpPost("{id:int}/procesar")]
    public async Task<ActionResult<DevolucionDto>> Procesar(int id) =>
        Ok(await devoluciones.ProcesarAsync(id, UsuarioActual.Desde(User)));
}

/// <summary>
/// Aviso de la pasarela (Libélula o la simulada). PÚBLICO, sin JWT: lo llama un servidor externo.
/// Libélula agrega ?transaction_id=... al callback_url, que ya lleva el identificador del cobro; la
/// simulada manda los dos. El aviso no prueba nada: solo dispara la verificación contra la pasarela.
/// Un aviso inválido responde 200 con estado DESCARTADO y queda en el log.
/// </summary>
[ApiController]
[Route("api/pasarela/callback")]
[AllowAnonymous]
public class PasarelaCallbackController(IAcreditacionService acreditacion) : ControllerBase
{
    [HttpGet, HttpPost]
    public async Task<ActionResult<AvisoRecibidoDto>> Aviso(
        [FromQuery(Name = "transaction_id")] string? transactionId,
        [FromQuery(Name = "identificador")] string? identificador) =>
        Ok(await acreditacion.ProcesarAvisoAsync(identificador, transactionId, HttpContext.Connection.RemoteIpAddress?.ToString()));
}
