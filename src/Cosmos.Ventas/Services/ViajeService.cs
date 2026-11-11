using Cosmos.Ventas.Clients;
using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services.Interfaces;

namespace Cosmos.Ventas.Services;

public class ViajeService(
    IViajeRepository viajes,
    IReservaService reservas,
    IUnitOfWork uow,
    ICatalogoClient catalogo) : IViajeService
{
    public async Task<ViajeDto> ProgramarAsync(ProgramarViajeDto dto, UsuarioActual usuario)
    {
        // 1) Datos de Catálogo (fuera de cualquier transacción: no se retienen bloqueos durante HTTP)
        var horario = await catalogo.ObtenerHorarioAsync(dto.IdHorario);
        if (!horario.Activo)
            throw new BadRequestException($"El horario {horario.IdHorario} está inactivo.");

        var dia = Dias.Codigo(dto.FechaSalida);
        if (!horario.Dias.Contains(dia))
            throw new BadRequestException(
                $"El horario de las {horario.HoraSalida:HH\\:mm} no opera los {dia} (opera: {string.Join(", ", horario.Dias)}).");

        var salida = dto.FechaSalida.ToDateTime(horario.HoraSalida);
        if (salida <= DateTime.Now)
            throw new BadRequestException("No se puede programar un viaje con salida en el pasado.");
        var llegada = salida.AddMinutes(horario.DuracionMin);

        var ruta = await catalogo.ObtenerRutaAsync(horario.IdRuta);
        if (!ruta.Activo)
            throw new BadRequestException($"La ruta {ruta.Origen} - {ruta.Destino} está inactiva.");

        var bus = await catalogo.ObtenerBusAsync(dto.IdBus);
        if (!bus.Activo)
            throw new BadRequestException($"El bus {bus.NumeroInterno} está inactivo.");
        var plano = await catalogo.ObtenerPlanoAsync(dto.IdBus);
        if (plano.Asientos.Count == 0)
            throw new BadRequestException($"El bus {bus.NumeroInterno} no tiene asientos en su plano.");

        // 2) Reglas propias de Ventas
        if (await viajes.ExisteHorarioFechaAsync(dto.IdHorario, dto.FechaSalida))
            throw new ConflictException(
                $"Ya existe un viaje para el horario de las {horario.HoraSalida:HH\\:mm} del {dto.FechaSalida:yyyy-MM-dd}.");

        var cruce = await viajes.BuscarSolapadoDelBusAsync(dto.IdBus, salida, llegada);
        if (cruce is not null)
            throw new ConflictException(
                $"El bus {bus.NumeroInterno} ya está asignado al viaje {cruce.IdViaje} " +
                $"({cruce.Origen} - {cruce.Destino}, {cruce.FechaHoraSalida:yyyy-MM-dd HH:mm} a {cruce.FechaHoraLlegada:yyyy-MM-dd HH:mm}).");

        // 3) Snapshot: a partir de aquí el viaje no depende de Catálogo
        var viaje = new Viaje
        {
            IdHorario = horario.IdHorario,
            IdBus = bus.IdBus,
            IdRuta = ruta.IdRuta,
            IdCiudadOrigen = ruta.IdCiudadOrigen,
            IdCiudadDestino = ruta.IdCiudadDestino,
            IdTipoServicio = plano.IdTipoServicio,
            Origen = ruta.Origen,
            Destino = ruta.Destino,
            TipoServicio = plano.TipoServicio,
            BusNumeroInterno = bus.NumeroInterno,
            BusPlaca = bus.Placa,
            FechaSalida = dto.FechaSalida,
            FechaHoraSalida = salida,
            FechaHoraLlegada = llegada,
            IdUsuarioProgramo = usuario.Id,
            Asientos = plano.Asientos.Select(a => new ViajeAsiento
            {
                Numero = a.Numero, Piso = a.Piso, Fila = a.Fila, Columna = a.Columna,
                Ubicacion = a.Ubicacion, Estado = EstadoAsiento.LIBRE
            }).ToList()
        };

        await viajes.AgregarAsync(viaje);
        await uow.GuardarCambiosAsync(); // viaje + asientos en una sola transacción implícita
        return await ObtenerAsync(viaje.IdViaje);
    }

    public async Task<List<ViajeDto>> BuscarAsync(int? idOrigen, int? idDestino, DateOnly? fecha) =>
        (await viajes.BuscarAsync(idOrigen, idDestino, fecha, DateTime.Now)).Select(c => c.ToDto()).ToList();

    public async Task<ViajeDto> ObtenerAsync(int id) =>
        (await viajes.ObtenerConConteoAsync(id, DateTime.Now) ?? throw new NotFoundException($"No existe el viaje {id}.")).ToDto();

    public async Task<PlanoViajeDto> ObtenerPlanoAsync(int id)
    {
        var viaje = await viajes.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el viaje {id}.");

        // Respaldo del proceso en segundo plano: si estuviera detenido, aquí se liberan igual.
        await reservas.LiberarVencidasAsync(id);

        var asientos = await viajes.ListarAsientosAsync(id);
        return new PlanoViajeDto(
            viaje.IdViaje, viaje.Origen, viaje.Destino, viaje.FechaHoraSalida, viaje.TipoServicio,
            asientos.Count(a => a.Estado == EstadoAsiento.LIBRE),
            asientos.Count(a => a.Estado == EstadoAsiento.RESERVADO),
            asientos.Count(a => a.Estado == EstadoAsiento.VENDIDO),
            asientos.Select(a => new AsientoViajeDto(a.Numero, a.Piso, a.Fila, a.Columna, a.Ubicacion, a.Estado)).ToList());
    }
}
