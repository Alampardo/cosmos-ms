using Cosmos.Notificaciones.DTOs;
using Cosmos.Notificaciones.Models;
using Cosmos.Notificaciones.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Notificaciones.Controllers;

public static class Politicas
{
    /// <summary>Historial de correos: permiso NOTIFICACIONES_VER (emitido por Cosmos.Seguridad; en los datos iniciales, ADMIN).</summary>
    public const string VerNotificaciones = "VerNotificaciones";
    public const string PermisoVer = "NOTIFICACIONES_VER";
}

/// <summary>Historial de los correos enviados (o por enviar) a los compradores.</summary>
[ApiController]
[Route("api/notificaciones")]
[Authorize(Policy = Politicas.VerNotificaciones)]
public class NotificacionesController(INotificacionService service) : ControllerBase
{
    /// <summary>
    /// Más recientes primero. Filtros: estado (PENDIENTE, ENVIADO, OMITIDO), tipo (clave del evento, p. ej.
    /// venta.boletos-emitidos), idReserva, destinatario (contiene) y fecha de registro desde/hasta. Paginado.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<NotificacionResumenDto>>> Listar(
        [FromQuery] EstadoNotificacion? estado, [FromQuery] string? tipo, [FromQuery] int? idReserva,
        [FromQuery] string? destinatario, [FromQuery] DateOnly? desde, [FromQuery] DateOnly? hasta,
        [FromQuery] int? pagina, [FromQuery] int? tamano) =>
        Ok(await service.ListarAsync(new FiltroNotificaciones(estado, tipo, idReserva, destinatario, desde, hasta),
            Paginacion.Crear(pagina, tamano)));

    /// <summary>Una notificación con el correo completo (texto y HTML).</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<NotificacionDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));
}
