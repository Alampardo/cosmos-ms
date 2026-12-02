using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Ventas.Controllers;

/// <summary>
/// Gestión de clientes (quienes compran), con CLIENTES_GESTIONAR. Las compras de un cliente se listan con
/// GET /api/ventas?idCliente={id}. Un pasajero no tiene este permiso: no ve datos de otros compradores.
/// </summary>
[ApiController]
[Route("api/clientes")]
[Authorize(Policy = Politicas.GestionarClientes)]
public class ClientesController(IClienteService clientes) : ControllerBase
{
    /// <summary>
    /// q: documento, nombre, teléfono o correo (contiene). documento: coincidencia exacta (la usa la venta
    /// para completar los datos de un cliente ya registrado). Paginado en la base, por apellido.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<ClienteFichaDto>>> Listar(
        [FromQuery] string? q, [FromQuery] string? documento, [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await clientes.ListarAsync(q, documento, Paginacion.Crear(pagina, tamano)));

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClienteFichaDto>> Obtener(int id) => Ok(await clientes.ObtenerAsync(id));

    [HttpPost]
    public async Task<ActionResult<ClienteFichaDto>> Crear(ClienteGuardarDto dto)
    {
        var c = await clientes.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = c.IdCliente }, c);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ClienteFichaDto>> Actualizar(int id, ClienteGuardarDto dto) =>
        Ok(await clientes.ActualizarAsync(id, dto));

    /// <summary>Solo clientes sin reservas ni compras; si no, 409.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Eliminar(int id)
    {
        await clientes.EliminarAsync(id);
        return NoContent();
    }
}
