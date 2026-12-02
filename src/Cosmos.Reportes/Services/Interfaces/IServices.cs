using Cosmos.Mensajeria;
using Cosmos.Reportes.DTOs;

namespace Cosmos.Reportes.Services.Interfaces;

/// <summary>
/// Lado de ESCRITURA del modelo de lectura: aplica cada evento una sola vez (idempotencia por IdEvento)
/// y con operaciones que tampoco duplican si se repiten.
/// </summary>
public interface IProyeccionService
{
    Task AplicarViajeProgramadoAsync(ViajeProgramadoEvento e, Sobre sobre);
    Task AplicarBoletosEmitidosAsync(BoletosEmitidosEvento e, Sobre sobre);
    Task AplicarBoletosAnuladosAsync(BoletosAnuladosEvento e, Sobre sobre);
    Task AplicarPagoConfirmadoAsync(PagoConfirmadoEvento e, Sobre sobre);
    Task AplicarBoletoReprogramadoAsync(BoletoReprogramadoEvento e, Sobre sobre);
}

/// <summary>Lado de CONSULTA: reportes parametrizados por rango de fechas.</summary>
public interface IReporteService
{
    Task<VentasPorVendedorDto> VentasPorVendedorAsync(DateOnly desde, DateOnly hasta, string? sucursal);
    Task<OcupacionPorRutaDto> OcupacionPorRutaAsync(DateOnly desde, DateOnly hasta);
    Task<IngresosPorPeriodoDto> IngresosPorPeriodoAsync(DateOnly desde, DateOnly hasta, string agrupacion);
    Task<AnuladosReprogramadosDto> AnuladosReprogramadosAsync(DateOnly desde, DateOnly hasta);
}
