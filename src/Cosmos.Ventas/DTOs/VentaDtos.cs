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

    /// <summary>Por qué se anula (queda registrado en cada boleto y en la devolución).</summary>
    [Required(ErrorMessage = "Indique el motivo de la anulación."),
     MinLength(5, ErrorMessage = "El motivo debe tener al menos 5 caracteres."),
     MaxLength(200, ErrorMessage = "El motivo no puede superar 200 caracteres.")]
    public string Motivo { get; set; } = null!;
}

/// <summary>HU32: traslada un boleto vigente a otro viaje de la misma ruta y tipo de servicio.</summary>
public class ReprogramarDto
{
    [Required, Range(1, int.MaxValue)] public int IdViaje { get; set; }
    [Required, Range(1, 999)] public short NumeroAsiento { get; set; }

    [Required(ErrorMessage = "Indique el motivo de la reprogramación."),
     MinLength(5, ErrorMessage = "El motivo debe tener al menos 5 caracteres."),
     MaxLength(200, ErrorMessage = "El motivo no puede superar 200 caracteres.")]
    public string Motivo { get; set; } = null!;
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
    IReadOnlyList<ReservaAsientoDto> Asientos,
    /// <summary>Segundos que le quedan a la reserva PENDIENTE, calculados con el reloj del servidor
    /// (así la cuenta regresiva del frontend no depende del reloj del navegador). 0 si no está pendiente.</summary>
    int SegundosRestantes);

public record BoletoDto(
    int IdBoleto,
    string Codigo,
    short NumeroAsiento,
    byte Piso,
    string Ubicacion,
    PersonaResumenDto Pasajero,
    decimal Precio,
    EstadoBoleto Estado,
    DateTime? FechaAnulacion,
    string? MotivoAnulacion,
    /// <summary>QR (PNG en data URI) con el código de verificación del boleto.</summary>
    string Qr,
    /// <summary>Viaje del boleto. Coincide con el de la venta salvo en un boleto reprogramado a otro viaje.</summary>
    ViajeResumenDto? Viaje = null,
    DateTime? FechaReprogramacion = null,
    string? MotivoReprogramacion = null,
    /// <summary>Boleto del que proviene este por una reprogramación.</summary>
    int? IdBoletoOrigen = null);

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
