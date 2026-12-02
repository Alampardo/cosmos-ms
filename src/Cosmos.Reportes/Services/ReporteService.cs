using System.Globalization;
using Cosmos.Mensajeria;
using Cosmos.Reportes.DTOs;
using Cosmos.Reportes.Exceptions;
using Cosmos.Reportes.Models;
using Cosmos.Reportes.Repositories.Interfaces;
using Cosmos.Reportes.Services.Interfaces;

namespace Cosmos.Reportes.Services;

/// <summary>
/// Reportes sobre el modelo de lectura. Cada uno filtra por rango de fechas en la base (índices por fecha)
/// y agrupa en memoria lo que queda dentro del rango, en hora local (Bolivia).
/// </summary>
public class ReporteService(ILecturaRepository lectura) : IReporteService
{
    public const int MaxDias = 366;
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-BO");

    public async Task<VentasPorVendedorDto> VentasPorVendedorAsync(DateOnly desde, DateOnly hasta, string? sucursal)
    {
        Validar(desde, hasta);
        var boletos = await lectura.BoletosVendidosEntreAsync(Inicio(desde), FinExclusivo(hasta));
        if (!string.IsNullOrWhiteSpace(sucursal))
            boletos = boletos.Where(b => string.Equals(EtiquetaSucursal(b), sucursal.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();

        var filas = boletos
            .GroupBy(b => (Sucursal: EtiquetaSucursal(b), b.Vendedor))
            .Select(g => FilaVentas(g.Key.Sucursal, g.Key.Vendedor, g.ToList()))
            .OrderBy(f => f.Sucursal).ThenByDescending(f => f.MontoNeto).ThenBy(f => f.Vendedor)
            .ToList();
        return new VentasPorVendedorDto(new RangoDto(desde, hasta), filas, FilaVentas("Total", "", boletos));
    }

    public async Task<OcupacionPorRutaDto> OcupacionPorRutaAsync(DateOnly desde, DateOnly hasta)
    {
        Validar(desde, hasta);
        var viajes = await lectura.ViajesConSalidaEntreAsync(Inicio(desde), FinExclusivo(hasta));
        // Sin capacidad conocida (viaje programado antes de existir Reportes) no se puede calcular la ocupación.
        var conCapacidad = viajes.Where(v => v.Capacidad is > 0).ToList();
        var vendidos = (await lectura.BoletosVigentesDeViajesAsync(conCapacidad.Select(v => v.IdViaje).ToList()))
            .GroupBy(b => b.IdViaje).ToDictionary(g => g.Key, g => g.ToList());

        FilaOcupacionRutaDto Fila(int idRuta, string ruta, IReadOnlyCollection<ViajeLectura> vs)
        {
            var boletos = vs.SelectMany(v => vendidos.GetValueOrDefault(v.IdViaje) ?? []).ToList();
            var ofrecidos = vs.Sum(v => v.Capacidad!.Value);
            return new FilaOcupacionRutaDto(idRuta, ruta, vs.Count, ofrecidos, boletos.Count,
                ofrecidos == 0 ? 0 : Math.Round(boletos.Count * 100m / ofrecidos, 1), boletos.Sum(b => b.Precio));
        }

        var filas = conCapacidad.GroupBy(v => (v.IdRuta, v.Ruta))
            .Select(g => Fila(g.Key.IdRuta, g.Key.Ruta, g.ToList()))
            .OrderByDescending(f => f.OcupacionPorcentaje).ThenBy(f => f.Ruta)
            .ToList();
        return new OcupacionPorRutaDto(new RangoDto(desde, hasta), filas, Fila(0, "Total", conCapacidad), viajes.Count - conCapacidad.Count);
    }

    public async Task<IngresosPorPeriodoDto> IngresosPorPeriodoAsync(DateOnly desde, DateOnly hasta, string agrupacion)
    {
        Validar(desde, hasta);
        var modo = (agrupacion ?? "dia").Trim().ToLowerInvariant();
        if (modo is not ("dia" or "semana" or "mes"))
            throw new BadRequestException("La agrupación debe ser dia, semana o mes.");

        var emitidos = await lectura.BoletosVendidosEntreAsync(Inicio(desde), FinExclusivo(hasta));
        var anulados = await lectura.BoletosAnuladosEntreAsync(Inicio(desde), FinExclusivo(hasta));
        var pagos = await lectura.PagosAcreditadosEntreAsync(Inicio(desde), FinExclusivo(hasta));

        FilaIngresosDto Fila(string periodo, DateOnly ini, DateOnly fin)
        {
            bool Dentro(DateTime f) { var d = DateOnly.FromDateTime(f); return d >= ini && d <= fin; }
            var em = emitidos.Where(b => Dentro(b.FechaVenta)).ToList();
            var an = anulados.Where(b => Dentro(b.FechaAnulacion!.Value)).ToList();
            var montoEmitido = em.Sum(b => b.Precio);
            var montoAnulado = an.Sum(b => b.Precio);
            return new FilaIngresosDto(periodo, ini, fin, em.Count, montoEmitido,
                em.Where(b => b.Canal == Canales.Ventanilla).Sum(b => b.Precio),
                em.Where(b => b.Canal == Canales.EnLinea).Sum(b => b.Precio),
                an.Count, montoAnulado, montoEmitido - montoAnulado,
                pagos.Where(p => Dentro(p.FechaAcreditacion)).Sum(p => p.Monto));
        }

        var filas = Periodos(desde, hasta, modo).Select(p => Fila(p.Nombre, p.Inicio, p.Fin)).ToList();
        return new IngresosPorPeriodoDto(new RangoDto(desde, hasta), modo, filas, Fila("Total", desde, hasta));
    }

    public async Task<AnuladosReprogramadosDto> AnuladosReprogramadosAsync(DateOnly desde, DateOnly hasta)
    {
        Validar(desde, hasta);
        var boletos = await lectura.BoletosAnuladosOReprogramadosEntreAsync(Inicio(desde), FinExclusivo(hasta));
        var filas = boletos
            .Select(b => b.Estado == EstadosBoleto.Anulado
                ? new FilaAnuladoReprogramadoDto(b.FechaAnulacion!.Value, EstadosBoleto.Anulado, b.Codigo, b.Ruta, b.FechaHoraSalida,
                    b.NumeroAsiento, b.ClienteNombre, b.Vendedor, b.Precio, b.MotivoAnulacion, b.Responsable, null)
                : new FilaAnuladoReprogramadoDto(b.FechaReprogramacion!.Value, EstadosBoleto.Reprogramado, b.Codigo, b.Ruta, b.FechaHoraSalida,
                    b.NumeroAsiento, b.ClienteNombre, b.Vendedor, b.Precio, b.MotivoReprogramacion, b.Responsable, b.ReprogramadoA))
            .OrderByDescending(f => f.Fecha)
            .ToList();
        var anulados = filas.Where(f => f.Tipo == EstadosBoleto.Anulado).ToList();
        return new AnuladosReprogramadosDto(new RangoDto(desde, hasta), filas, anulados.Count, anulados.Sum(f => f.Precio),
            filas.Count - anulados.Count);
    }

    // ------------------------------------------------------------------ ayudas

    /// <summary>Sucursal del boleto; sin sucursal: "En línea" (compra con QR) o "Sin sucursal".</summary>
    public static string EtiquetaSucursal(BoletoLectura b) =>
        b.Sucursal ?? (b.Canal == Canales.EnLinea ? "En línea" : "Sin sucursal");

    private static FilaVentasVendedorDto FilaVentas(string sucursal, string vendedor, IReadOnlyCollection<BoletoLectura> bs)
    {
        var anulados = bs.Where(b => b.Estado == EstadosBoleto.Anulado).ToList();
        var emitido = bs.Sum(b => b.Precio);
        var anulado = anulados.Sum(b => b.Precio);
        return new FilaVentasVendedorDto(sucursal, vendedor,
            string.Join(", ", bs.Select(b => b.Canal == Canales.EnLinea ? "En línea" : "Ventanilla").Distinct().Order()),
            bs.Select(b => b.IdVenta).Distinct().Count(), bs.Count, emitido, anulados.Count, anulado, emitido - anulado);
    }

    /// <summary>Períodos que cubren el rango; el primero y el último se recortan a sus extremos.</summary>
    public static IEnumerable<(string Nombre, DateOnly Inicio, DateOnly Fin)> Periodos(DateOnly desde, DateOnly hasta, string modo)
    {
        var d = desde;
        while (d <= hasta)
        {
            DateOnly finNatural;
            string nombre;
            switch (modo)
            {
                case "semana":
                    var lunes = d.AddDays(-(((int)d.DayOfWeek + 6) % 7));
                    finNatural = lunes.AddDays(6);
                    nombre = $"Semana {ISOWeek.GetWeekOfYear(lunes.ToDateTime(TimeOnly.MinValue))} ({lunes:dd/MM} – {finNatural:dd/MM/yyyy})";
                    break;
                case "mes":
                    finNatural = new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month));
                    nombre = Es.TextInfo.ToTitleCase(d.ToString("MMMM yyyy", Es));
                    break;
                default:
                    finNatural = d;
                    nombre = d.ToString("dd/MM/yyyy");
                    break;
            }
            var fin = finNatural > hasta ? hasta : finNatural;
            yield return (nombre, d, fin);
            d = fin.AddDays(1);
        }
    }

    private static void Validar(DateOnly desde, DateOnly hasta)
    {
        if (desde > hasta) throw new BadRequestException("La fecha 'desde' no puede ser posterior a 'hasta'.");
        if (hasta.DayNumber - desde.DayNumber + 1 > MaxDias)
            throw new BadRequestException($"El rango no puede superar {MaxDias} días.");
    }

    private static DateTime Inicio(DateOnly d) => d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local);
    private static DateTime FinExclusivo(DateOnly d) => d.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local);
}
