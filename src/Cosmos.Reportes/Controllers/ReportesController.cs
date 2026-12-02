using Cosmos.Reportes.DTOs;
using Cosmos.Reportes.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Cosmos.Reportes.Controllers;

public static class Politicas
{
    /// <summary>Consultar reportes: permiso REPORTES_VER (emitido por Cosmos.Seguridad).</summary>
    public const string VerReportes = "VerReportes";
    public const string PermisoVer = "REPORTES_VER";
}

/// <summary>
/// Reportes del modelo de lectura (CQRS). Todos exigen REPORTES_VER y un rango de fechas
/// (yyyy-MM-dd, inclusive, máximo 366 días).
/// </summary>
[ApiController]
[Route("api/reportes")]
[Authorize(Policy = Politicas.VerReportes)]
public class ReportesController(IReporteService reportes) : ControllerBase
{
    /// <summary>Ventas por sucursal y vendedor (por fecha de venta). Filtro opcional por sucursal.</summary>
    [HttpGet("ventas-por-vendedor")]
    public async Task<ActionResult<VentasPorVendedorDto>> VentasPorVendedor(
        [FromQuery, BindRequired] DateOnly desde, [FromQuery, BindRequired] DateOnly hasta, [FromQuery] string? sucursal) =>
        Ok(await reportes.VentasPorVendedorAsync(desde, hasta, sucursal));

    /// <summary>Ocupación por ruta de los viajes con salida en el rango.</summary>
    [HttpGet("ocupacion-por-ruta")]
    public async Task<ActionResult<OcupacionPorRutaDto>> OcupacionPorRuta([FromQuery, BindRequired] DateOnly desde, [FromQuery, BindRequired] DateOnly hasta) =>
        Ok(await reportes.OcupacionPorRutaAsync(desde, hasta));

    /// <summary>Ingresos por período: agrupacion = dia | semana | mes.</summary>
    [HttpGet("ingresos")]
    public async Task<ActionResult<IngresosPorPeriodoDto>> Ingresos(
        [FromQuery, BindRequired] DateOnly desde, [FromQuery, BindRequired] DateOnly hasta, [FromQuery] string agrupacion = "dia") =>
        Ok(await reportes.IngresosPorPeriodoAsync(desde, hasta, agrupacion));

    /// <summary>Boletos anulados y reprogramados en el rango, con su motivo y responsable (HU44).</summary>
    [HttpGet("anulados-reprogramados")]
    public async Task<ActionResult<AnuladosReprogramadosDto>> AnuladosReprogramados(
        [FromQuery, BindRequired] DateOnly desde, [FromQuery, BindRequired] DateOnly hasta) =>
        Ok(await reportes.AnuladosReprogramadosAsync(desde, hasta));
}
