using System.ComponentModel.DataAnnotations;

namespace Cosmos.Catalogo.DTOs;

public record RutaDto(
    int IdRuta,
    int IdCiudadOrigen,
    string Origen,
    int IdCiudadDestino,
    string Destino,
    decimal DistanciaKm,
    int TiempoEstimadoMin,
    bool Activo);

public class RutaSaveDto
{
    [Required, Range(1, int.MaxValue)] public int IdCiudadOrigen { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdCiudadDestino { get; set; }
    [Required, Range(0.1, 99999.9)] public decimal DistanciaKm { get; set; }
    [Required, Range(1, 10080)] public int TiempoEstimadoMin { get; set; }
    public bool Activo { get; set; } = true;
}

public record HorarioDto(
    int IdHorario,
    int IdRuta,
    string Origen,
    string Destino,
    TimeOnly HoraSalida,
    TimeOnly HoraLlegada,
    bool LlegaDiaSiguiente,
    int DuracionMin,
    IReadOnlyList<string> Dias,
    bool Activo);

public class HorarioSaveDto
{
    [Required, Range(1, int.MaxValue)] public int IdRuta { get; set; }
    /// <summary>Formato "HH:mm:ss" o "HH:mm".</summary>
    [Required] public TimeOnly HoraSalida { get; set; }
    /// <summary>Si es menor que la salida, se entiende que llega al día siguiente.</summary>
    [Required] public TimeOnly HoraLlegada { get; set; }
    /// <summary>Códigos: LUN, MAR, MIE, JUE, VIE, SAB, DOM.</summary>
    [Required, MinLength(1)] public List<string> Dias { get; set; } = new();
    public bool Activo { get; set; } = true;
}

public record TipoServicioDto(int IdTipoServicio, string Nombre, string? Descripcion);

public class TipoServicioSaveDto
{
    [Required, MaxLength(30)] public string Nombre { get; set; } = null!;
    [MaxLength(255)] public string? Descripcion { get; set; }
}

public record TarifaDto(
    int IdTarifa,
    int IdRuta,
    string Origen,
    string Destino,
    int IdTipoServicio,
    string TipoServicio,
    decimal Precio,
    DateOnly VigenteDesde,
    DateOnly? VigenteHasta);

public class TarifaSaveDto
{
    [Required, Range(1, int.MaxValue)] public int IdRuta { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdTipoServicio { get; set; }
    [Required, Range(0.01, 99999999.99)] public decimal Precio { get; set; }
    [Required] public DateOnly VigenteDesde { get; set; }
    /// <summary>Null = sin fecha de fin.</summary>
    public DateOnly? VigenteHasta { get; set; }
}
