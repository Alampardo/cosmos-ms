namespace Cosmos.Reportes.DTOs;

/// <summary>Rango de fechas del reporte (inclusive en ambos extremos, por día local).</summary>
public record RangoDto(DateOnly Desde, DateOnly Hasta);

// ---------------------------------------------------------------- 1. ventas por sucursal y vendedor

/// <summary>
/// Boletos vendidos en el rango (por fecha de venta), agrupados por sucursal y vendedor. "Anulados" son
/// los de esas mismas ventas que después se anularon; el neto es lo vendido menos lo anulado.
/// </summary>
public record FilaVentasVendedorDto(
    string Sucursal, string Vendedor, string Canal, int Ventas, int BoletosEmitidos, decimal MontoEmitido,
    int BoletosAnulados, decimal MontoAnulado, decimal MontoNeto);

public record VentasPorVendedorDto(RangoDto Rango, IReadOnlyList<FilaVentasVendedorDto> Filas, FilaVentasVendedorDto Totales);

// ---------------------------------------------------------------- 2. ocupación por ruta

/// <summary>
/// Viajes con salida en el rango, agrupados por ruta: asientos ofrecidos (capacidad de los viajes),
/// vendidos (boletos vigentes) y porcentaje de ocupación.
/// </summary>
public record FilaOcupacionRutaDto(
    int IdRuta, string Ruta, int Viajes, int AsientosOfrecidos, int AsientosVendidos, decimal OcupacionPorcentaje, decimal Ingresos);

public record OcupacionPorRutaDto(RangoDto Rango, IReadOnlyList<FilaOcupacionRutaDto> Filas, FilaOcupacionRutaDto Totales,
    int ViajesSinCapacidad);

// ---------------------------------------------------------------- 3. ingresos por período

/// <summary>
/// Por período (día, semana o mes): lo emitido (por fecha de venta) separado por canal, lo anulado (por
/// fecha de anulación) y el neto. Los pagos acreditados por la pasarela se informan aparte (incluyen
/// pagos tardíos que después se devolvieron).
/// </summary>
public record FilaIngresosDto(
    string Periodo, DateOnly Inicio, DateOnly Fin, int BoletosEmitidos, decimal MontoEmitido, decimal Ventanilla, decimal EnLinea,
    int BoletosAnulados, decimal MontoAnulado, decimal MontoNeto, decimal PagosAcreditados);

public record IngresosPorPeriodoDto(RangoDto Rango, string Agrupacion, IReadOnlyList<FilaIngresosDto> Filas, FilaIngresosDto Totales);
