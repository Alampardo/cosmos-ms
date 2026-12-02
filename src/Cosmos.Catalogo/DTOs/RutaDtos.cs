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
    bool Activo,
    List<ParadaDto> Paradas);

/// <summary>Parada de paso (informativa): por dónde pasa el bus y a cuánto de la salida.</summary>
public record ParadaDto(int Orden, string Nombre, int MinutosDesdeOrigen);

public class RutaSaveDto
{
    [Required, Range(1, int.MaxValue)] public int IdCiudadOrigen { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdCiudadDestino { get; set; }
    [Required, Range(0.1, 99999.9)] public decimal DistanciaKm { get; set; }
    [Required, Range(1, 10080)] public int TiempoEstimadoMin { get; set; }
    public bool Activo { get; set; } = true;
    /// <summary>
    /// Paradas de paso, en cualquier orden (se ordenan por minutos). Null = no se tocan (clientes que no
    /// las conocen); lista vacía = la ruta queda sin paradas.
    /// </summary>
    [MaxLength(RutaSaveDto.MaxParadas)] public List<ParadaSaveDto>? Paradas { get; set; }

    public const int MaxParadas = 15;
}

public class ParadaSaveDto
{
    [Required, MinLength(2), MaxLength(80)] public string Nombre { get; set; } = null!;
    [Required, Range(1, 10079)] public int MinutosDesdeOrigen { get; set; }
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
