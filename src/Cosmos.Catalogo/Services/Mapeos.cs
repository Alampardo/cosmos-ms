using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Models;

namespace Cosmos.Catalogo.Services;

public static class Mapeos
{
    public static DepartamentoDto ToDto(this Departamento d) => new(d.IdDepartamento, d.Nombre);

    public static CiudadDto ToDto(this Ciudad c) =>
        new(c.IdCiudad, c.Nombre, c.IdDepartamento, c.Departamento.Nombre);

    public static RutaDto ToDto(this Ruta r) => new(
        r.IdRuta, r.IdCiudadOrigen, r.CiudadOrigen.Nombre, r.IdCiudadDestino, r.CiudadDestino.Nombre,
        r.DistanciaKm, r.TiempoEstimadoMin, r.Activo,
        r.Paradas.OrderBy(p => p.Orden).Select(p => new ParadaDto(p.Orden, p.Nombre, p.MinutosDesdeOrigen)).ToList());

    public static SucursalDto ToDto(this Sucursal s) => new(
        s.IdSucursal, s.Nombre, s.IdCiudad, s.Ciudad.Nombre, s.Ciudad.Departamento.Nombre, s.Direccion, s.Activo);

    public static HorarioDto ToDto(this Horario h)
    {
        var llegaDiaSiguiente = h.HoraLlegada < h.HoraSalida;
        var duracion = (int)(h.HoraLlegada - h.HoraSalida).TotalMinutes; // TimeOnly resta "dando la vuelta" a las 24 h
        return new HorarioDto(
            h.IdHorario, h.IdRuta, h.Ruta.CiudadOrigen.Nombre, h.Ruta.CiudadDestino.Nombre,
            h.HoraSalida, h.HoraLlegada, llegaDiaSiguiente, duracion, Dias.Codigos(h), h.Activo);
    }

    public static TipoServicioDto ToDto(this TipoServicio t) => new(t.IdTipoServicio, t.Nombre, t.Descripcion);

    public static TarifaDto ToDto(this Tarifa t) => new(
        t.IdTarifa, t.IdRuta, t.Ruta.CiudadOrigen.Nombre, t.Ruta.CiudadDestino.Nombre,
        t.IdTipoServicio, t.TipoServicio.Nombre, t.Precio, t.VigenteDesde, t.VigenteHasta);

    public static BusDto ToDto(this Bus b) => new(
        b.IdBus, b.NumeroInterno, b.Placa, b.Marca, b.Modelo, b.Anio,
        b.IdTipoServicio, b.TipoServicio.Nombre, b.Activo, b.Plano?.Asientos.Count ?? 0);

    public static PlanoDto ToPlanoDto(this Bus b)
    {
        var asientos = (b.Plano?.Asientos ?? [])
            .OrderBy(a => a.Numero)
            .Select(a => new AsientoDto(a.IdAsiento, a.Numero, a.Piso, a.Fila, a.Columna, a.Ubicacion))
            .ToList();
        return new PlanoDto(
            b.IdBus, b.NumeroInterno, b.Placa, b.IdTipoServicio, b.TipoServicio.Nombre,
            b.Plano?.Descripcion, b.Plano?.CantidadPisos ?? 0, asientos.Count, asientos);
    }
}

/// <summary>Conversión entre las 7 columnas booleanas del horario y los códigos LUN..DOM.</summary>
public static class Dias
{
    public static readonly string[] Validos = ["LUN", "MAR", "MIE", "JUE", "VIE", "SAB", "DOM"];

    public static List<string> Codigos(Horario h)
    {
        bool[] flags = [h.Lunes, h.Martes, h.Miercoles, h.Jueves, h.Viernes, h.Sabado, h.Domingo];
        return Validos.Where((_, i) => flags[i]).ToList();
    }

    public static void Aplicar(Horario h, IEnumerable<string> codigos)
    {
        var set = codigos.Select(c => c.Trim().ToUpperInvariant()).ToHashSet();
        h.Lunes = set.Contains("LUN");
        h.Martes = set.Contains("MAR");
        h.Miercoles = set.Contains("MIE");
        h.Jueves = set.Contains("JUE");
        h.Viernes = set.Contains("VIE");
        h.Sabado = set.Contains("SAB");
        h.Domingo = set.Contains("DOM");
    }
}
