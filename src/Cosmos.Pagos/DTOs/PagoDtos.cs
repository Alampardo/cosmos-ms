using System.ComponentModel.DataAnnotations;
using Cosmos.Pagos.Models;

namespace Cosmos.Pagos.DTOs;

/// <summary>
/// Pedido de cobro. Solo el id de la reserva: el monto lo consulta Pagos a Ventas.
/// Si el cliente manda un campo "monto", se ignora.
/// </summary>
public class CrearPagoDto
{
    [Required, Range(1, int.MaxValue)] public int IdReserva { get; set; }
}

public record DevolucionDto(
    int IdDevolucion,
    int IdPago,
    decimal Monto,
    MotivoDevolucion Motivo,
    string? Detalle,
    EstadoDevolucion Estado,
    DateTime FechaRegistro,
    DateTime? FechaProceso);

public record PagoDto(
    int IdPago,
    int IdReserva,
    string Username,
    decimal Monto,
    string Moneda,
    string Pasarela,
    string Identificador,
    string? IdTransaccion,
    string? CodigoRecaudacion,
    string? UrlPasarela,
    /// <summary>URL o data URI de la imagen del QR.</summary>
    string? Qr,
    EstadoPago Estado,
    string? Motivo,
    decimal? MontoAcreditado,
    decimal MontoDevuelto,
    DateTime FechaCreacion,
    DateTime FechaExpiracion,
    DateTime? FechaAcreditacion,
    IReadOnlyList<DevolucionDto> Devoluciones,
    /// <summary>Segundos hasta el vencimiento de la reserva, con el reloj del servidor (0 si ya no espera pago).</summary>
    int SegundosRestantes);

/// <summary>Respuesta al callback de la pasarela: no expone datos del pago.</summary>
public record AvisoRecibidoDto(string Identificador, string Estado);
