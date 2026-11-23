using Cosmos.Ventas.Models;

namespace Cosmos.Ventas.DTOs;

/// <summary>
/// Una página de resultados. La búsqueda de viajes, las ventas y los boletos crecen sin límite,
/// así que se paginan en la base (OFFSET/LIMIT), no en el navegador.
/// </summary>
public record PaginaDto<T>(IReadOnlyList<T> Items, int Total, int Pagina, int Tamano)
{
    public int Paginas => Tamano == 0 ? 0 : (int)Math.Ceiling(Total / (double)Tamano);
}

/// <summary>Parámetros de página normalizados (1..n, tamaño 1..50).</summary>
public readonly record struct Paginacion(int Pagina, int Tamano)
{
    public const int TamanoMaximo = 50;
    public static Paginacion Crear(int? pagina, int? tamano) =>
        new(Math.Max(1, pagina ?? 1), Math.Clamp(tamano ?? 10, 1, TamanoMaximo));
    public int Saltar => (Pagina - 1) * Tamano;
}

/// <summary>Fila del listado de ventas.</summary>
public record VentaResumenDto(
    int IdVenta,
    int IdReserva,
    DateTime Fecha,
    string ClienteDocumento,
    string ClienteNombre,
    int IdViaje,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    int Boletos,
    int BoletosVigentes,
    decimal Total,
    EstadoVenta Estado,
    OrigenConfirmacion OrigenConfirmacion,
    string UsernameVendedor);

/// <summary>Fila del historial de boletos del usuario.</summary>
public record BoletoHistorialDto(
    int IdBoleto,
    string Codigo,
    int IdVenta,
    DateTime FechaCompra,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    string TipoServicio,
    short NumeroAsiento,
    PersonaResumenDto Pasajero,
    decimal Precio,
    EstadoBoleto Estado);
