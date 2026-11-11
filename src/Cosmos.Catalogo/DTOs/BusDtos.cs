using System.ComponentModel.DataAnnotations;
using Cosmos.Catalogo.Models;

namespace Cosmos.Catalogo.DTOs;

public record BusDto(
    int IdBus,
    string NumeroInterno,
    string Placa,
    string Marca,
    string Modelo,
    short Anio,
    int IdTipoServicio,
    string TipoServicio,
    bool Activo,
    int TotalAsientos);

public class BusSaveDto
{
    [Required, MaxLength(10)] public string NumeroInterno { get; set; } = null!;

    /// <summary>Placa boliviana, ej. 4521-KTR.</summary>
    [Required, MaxLength(10), RegularExpression(@"^\d{3,4}-?[A-Za-z]{3}$",
        ErrorMessage = "Placa inválida; formato esperado 1234-ABC.")]
    public string Placa { get; set; } = null!;

    [Required, MaxLength(50)] public string Marca { get; set; } = null!;
    [Required, MaxLength(80)] public string Modelo { get; set; } = null!;
    [Required] public short Anio { get; set; }
    [Required, Range(1, int.MaxValue)] public int IdTipoServicio { get; set; }
    public bool Activo { get; set; } = true;
}

public record AsientoDto(int IdAsiento, short Numero, byte Piso, byte Fila, byte Columna, UbicacionAsiento Ubicacion);

/// <summary>
/// Plano completo del bus. El tipo de servicio es del bus (no del asiento):
/// el precio de cualquier asiento = tarifa(ruta, IdTipoServicio).
/// </summary>
public record PlanoDto(
    int IdBus,
    string NumeroInterno,
    string Placa,
    int IdTipoServicio,
    string TipoServicio,
    string? Descripcion,
    byte CantidadPisos,
    int TotalAsientos,
    IReadOnlyList<AsientoDto> Asientos);

public class AsientoSaveDto
{
    [Required, Range(1, 999)] public short Numero { get; set; }
    [Required, Range(1, 2)] public byte Piso { get; set; }
    [Required, Range(1, 30)] public byte Fila { get; set; }
    [Required, Range(1, 6)] public byte Columna { get; set; }
    [Required] public UbicacionAsiento Ubicacion { get; set; }
}

public class PlanoSaveDto
{
    [MaxLength(100)] public string? Descripcion { get; set; }
    [Required, Range(1, 2)] public byte CantidadPisos { get; set; } = 1;
    [Required, MinLength(1)] public List<AsientoSaveDto> Asientos { get; set; } = new();
}
