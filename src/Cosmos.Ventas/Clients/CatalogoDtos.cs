namespace Cosmos.Ventas.Clients;

// Contratos de las respuestas de Cosmos.Catalogo (solo los campos que Ventas usa).

public record HorarioCatalogo(
    int IdHorario,
    int IdRuta,
    string Origen,
    string Destino,
    TimeOnly HoraSalida,
    TimeOnly HoraLlegada,
    bool LlegaDiaSiguiente,
    int DuracionMin,
    List<string> Dias,
    bool Activo);

public record RutaCatalogo(
    int IdRuta,
    int IdCiudadOrigen,
    string Origen,
    int IdCiudadDestino,
    string Destino,
    bool Activo);

public record BusCatalogo(
    int IdBus,
    string NumeroInterno,
    string Placa,
    int IdTipoServicio,
    string TipoServicio,
    bool Activo,
    int TotalAsientos);

public record AsientoCatalogo(int IdAsiento, short Numero, byte Piso, byte Fila, byte Columna, string Ubicacion);

public record PlanoCatalogo(
    int IdBus,
    string NumeroInterno,
    string Placa,
    int IdTipoServicio,
    string TipoServicio,
    byte CantidadPisos,
    int TotalAsientos,
    List<AsientoCatalogo> Asientos);

public record TarifaCatalogo(
    int IdTarifa,
    int IdRuta,
    int IdTipoServicio,
    string TipoServicio,
    decimal Precio,
    DateOnly VigenteDesde,
    DateOnly? VigenteHasta);
