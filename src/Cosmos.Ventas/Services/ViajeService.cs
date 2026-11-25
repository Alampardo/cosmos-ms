using Cosmos.Mensajeria;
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
    IOutbox outbox,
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
        await using (var tx = await uow.IniciarTransaccionAsync())
        {
            await uow.GuardarCambiosAsync();
            // Para Reportes (ocupación): el evento necesita el id del viaje, así que va después del primer
            // guardado pero dentro de la misma transacción.
            outbox.Agregar(Eventos.ViajeProgramado, new ViajeProgramadoEvento(viaje.Info(), viaje.Asientos.Count, DateTime.Now));
            await uow.GuardarCambiosAsync();
            await tx.CommitAsync();
        }
        outbox.AvisarPublicador();
        return await ObtenerAsync(viaje.IdViaje);
    }

    public async Task<PaginaDto<ViajeDto>> BuscarAsync(int? idOrigen, int? idDestino, DateOnly? fecha, Paginacion p)
    {
        var (items, total) = await viajes.BuscarAsync(idOrigen, idDestino, fecha, DateTime.Now, p);
        var precios = await PreciosAsync(items.Select(c => (c.Viaje.IdRuta, c.Viaje.IdTipoServicio)));
        return new PaginaDto<ViajeDto>(
            items.Select(c => c.ToDto(precios.GetValueOrDefault((c.Viaje.IdRuta, c.Viaje.IdTipoServicio)))).ToList(),
            total, p.Pagina, p.Tamano);
    }

    public async Task<PaginaDto<ViajeDto>> ListarAsync(DateOnly? desde, DateOnly? hasta, int? idRuta, EstadoViaje? estado, Paginacion p)
    {
        var (items, total) = await viajes.ListarAsync(desde, hasta, idRuta, estado, DateTime.Now, p);
        return new PaginaDto<ViajeDto>(items.Select(c => c.ToDto()).ToList(), total, p.Pagina, p.Tamano);
    }

    public async Task<ViajeDto> ObtenerAsync(int id)
    {
        var c = await viajes.ObtenerConConteoAsync(id, DateTime.Now) ?? throw new NotFoundException($"No existe el viaje {id}.");
        var precios = await PreciosAsync([(c.Viaje.IdRuta, c.Viaje.IdTipoServicio)]);
        return c.ToDto(precios.GetValueOrDefault((c.Viaje.IdRuta, c.Viaje.IdTipoServicio)));
    }

    /// <summary>
    /// Tarifa vigente hoy de cada (ruta, tipo de servicio) distinto: una consulta a Catálogo por par, no
    /// por viaje. Si Catálogo no responde o no hay tarifa, el precio queda null (la búsqueda sigue
    /// funcionando; el precio real se cotiza al reservar).
    /// </summary>
    private async Task<Dictionary<(int, int), decimal?>> PreciosAsync(IEnumerable<(int IdRuta, int IdTipoServicio)> pares)
    {
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var precios = new Dictionary<(int, int), decimal?>();
        foreach (var par in pares.Distinct())
        {
            try { precios[par] = (await catalogo.ObtenerTarifaVigenteAsync(par.IdRuta, par.IdTipoServicio, hoy)).Precio; }
            catch (AppException) { precios[par] = null; }
        }
        return precios;
    }

    public async Task<PlanoViajeDto> ObtenerPlanoAsync(int id)
    {
        var viaje = await viajes.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el viaje {id}.");

        // Respaldo del proceso en segundo plano: si estuviera detenido, aquí se liberan igual.
        await reservas.LiberarVencidasAsync(id);

        var asientos = await viajes.ListarAsientosAsync(id);
        return new PlanoViajeDto(
            viaje.IdViaje, viaje.Origen, viaje.Destino, viaje.FechaHoraSalida, viaje.TipoServicio,
            viaje.BusNumeroInterno, asientos.Count == 0 ? (byte)1 : asientos.Max(a => a.Piso),
            asientos.Count(a => a.Estado == EstadoAsiento.LIBRE),
            asientos.Count(a => a.Estado == EstadoAsiento.RESERVADO),
            asientos.Count(a => a.Estado == EstadoAsiento.VENDIDO),
            asientos.Select(a => new AsientoViajeDto(a.Numero, a.Piso, a.Fila, a.Columna, a.Ubicacion, a.Estado)).ToList());
    }
}
