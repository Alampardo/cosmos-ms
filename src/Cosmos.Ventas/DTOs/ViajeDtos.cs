using System.ComponentModel.DataAnnotations;
using Cosmos.Ventas.Models;

namespace Cosmos.Ventas.DTOs;

public class ProgramarViajeDto
{
    [Required, Range(1, int.MaxValue)] public int IdHorario { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdBus { get; set; }
    /// <summary>Fecha de salida (yyyy-MM-dd). Debe ser un día en que opera el horario.</summary>
    [Required] public DateOnly FechaSalida { get; set; }
}

public record ViajeDto(
    int IdViaje,
    int IdHorario,
    int IdRuta,
    int IdCiudadOrigen,
    string Origen,
    int IdCiudadDestino,
    string Destino,
    DateOnly FechaSalida,
    DateTime FechaHoraSalida,
    DateTime FechaHoraLlegada,
    int IdBus,
    string BusNumeroInterno,
    string BusPlaca,
    int IdTipoServicio,
    string TipoServicio,
    EstadoViaje Estado,
    int TotalAsientos,
    int AsientosLibres,
    /// <summary>Tarifa vigente hoy de (ruta, tipo de servicio), consultada a Catálogo. Null si no hay o
    /// Catálogo no responde. El precio definitivo se cotiza al reservar.</summary>
    decimal? Precio = null);

public record AsientoViajeDto(
    short Numero,
    byte Piso,
    byte Fila,
    byte Columna,
    string Ubicacion,
    EstadoAsiento Estado);

public record PlanoViajeDto(
    int IdViaje,
    string Origen,
    string Destino,
    DateTime FechaHoraSalida,
    string TipoServicio,
    string BusNumeroInterno,
    byte CantidadPisos,
    int Libres,
    int Reservados,
    int Vendidos,
    IReadOnlyList<AsientoViajeDto> Asientos);
