using System.ComponentModel.DataAnnotations;
using Cosmos.Ventas.Models;

namespace Cosmos.Ventas.DTOs;

public class PersonaDto
{
    [Required, MaxLength(20)] public string Documento { get; set; } = null!;
    [Required, MaxLength(100)] public string Nombres { get; set; } = null!;
    [Required, MaxLength(100)] public string Apellidos { get; set; } = null!;
    [MaxLength(20)] public string? Telefono { get; set; }
}

public class ClienteDto : PersonaDto
{
    [EmailAddress, MaxLength(150)] public string? Email { get; set; }
}

public class PasajeroDto : PersonaDto
{
    public DateOnly? FechaNacimiento { get; set; }
}

public class AsientoSolicitadoDto
{
    [Required, Range(1, 999)] public short Numero { get; set; }
    [Required] public PasajeroDto Pasajero { get; set; } = null!;
}

public class CrearReservaDto
{
    [Required, Range(1, int.MaxValue)] public int IdViaje { get; set; }
    /// <summary>Quien compra (puede no viajar).</summary>
    [Required] public ClienteDto Cliente { get; set; } = null!;
    /// <summary>Un asiento por pasajero, máximo 10 por reserva.</summary>
    [Required, MinLength(1), MaxLength(10)] public List<AsientoSolicitadoDto> Asientos { get; set; } = new();
}

public class AnularDto
{
    /// <summary>Boletos a anular. Vacío o ausente = todos los boletos vigentes de la venta.</summary>
    public List<int>? IdBoletos { get; set; }
}

public record PersonaResumenDto(string Documento, string Nombres, string Apellidos);

/// <summary>Cliente con datos de contacto (Pagos los envía a la pasarela).</summary>
public record ClienteResumenDto(string Documento, string Nombres, string Apellidos, string? Email, string? Telefono);

public record ReservaAsientoDto(short NumeroAsiento, PersonaResumenDto Pasajero, decimal Precio);

/// <summary>Cosmos.Pagos toma de aquí el monto a cobrar (Total): nunca del cliente.</summary>
public record ReservaDto(
    int IdReserva,
    int IdViaje,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    ClienteResumenDto Cliente,
    EstadoReserva Estado,
    DateTime FechaCreacion,
    DateTime ExpiraEn,
    decimal Total,
    int? IdVenta,
    IReadOnlyList<ReservaAsientoDto> Asientos);

public record BoletoDto(
    int IdBoleto,
    string Codigo,
    short NumeroAsiento,
    byte Piso,
    string Ubicacion,
    PersonaResumenDto Pasajero,
    decimal Precio,
    EstadoBoleto Estado);

public record VentaDto(
    int IdVenta,
    int IdReserva,
    DateTime Fecha,
    PersonaResumenDto Cliente,
    string UsernameVendedor,
    OrigenConfirmacion OrigenConfirmacion,
    int? IdPago,
    EstadoVenta Estado,
    decimal Total,
    ViajeResumenDto Viaje,
    IReadOnlyList<BoletoDto> Boletos);

public record ViajeResumenDto(
    int IdViaje,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    DateTime FechaHoraLlegada,
    string TipoServicio,
    string BusNumeroInterno,
    string BusPlaca);
