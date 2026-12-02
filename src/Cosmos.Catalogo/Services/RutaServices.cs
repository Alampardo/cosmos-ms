using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Exceptions;
using Cosmos.Catalogo.Models;
using Cosmos.Catalogo.Repositories.Interfaces;
using Cosmos.Catalogo.Services.Interfaces;

namespace Cosmos.Catalogo.Services;

public class RutaService(IRutaRepository repo, ICiudadRepository ciudades) : IRutaService
{
    public async Task<List<RutaDto>> ListarAsync(int? idOrigen, int? idDestino) =>
        (await repo.ListarAsync(idOrigen, idDestino)).Select(r => r.ToDto()).ToList();

    public async Task<RutaDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<RutaDto> CrearAsync(RutaSaveDto dto)
    {
        var paradas = await Validar(dto, null, []);
        var r = new Ruta();
        Copiar(dto, r, paradas);
        await repo.AgregarAsync(r);
        await repo.GuardarCambiosAsync();
        return (await Buscar(r.IdRuta)).ToDto();
    }

    public async Task<RutaDto> ActualizarAsync(int id, RutaSaveDto dto)
    {
        var r = await Buscar(id);
        var paradas = await Validar(dto, id, r.Paradas);
        Copiar(dto, r, paradas);
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var r = await Buscar(id);
        var (horarios, tarifas) = await repo.ContarUsoAsync(id);
        if (horarios + tarifas > 0)
            throw new ConflictException(
                $"La ruta {r.CiudadOrigen.Nombre} - {r.CiudadDestino.Nombre} está en uso " +
                $"({horarios} horario(s), {tarifas} tarifa(s)). Desactívela en lugar de eliminarla.");

        repo.Eliminar(r);
        await repo.GuardarCambiosAsync();
    }

    /// <summary>Valida la ruta y devuelve sus paradas ya ordenadas (las del DTO o, si no vinieron, las actuales).</summary>
    private async Task<List<RutaParada>> Validar(RutaSaveDto dto, int? excluirId, IEnumerable<RutaParada> actuales)
    {
        if (dto.IdCiudadOrigen == dto.IdCiudadDestino)
            throw new BadRequestException("La ciudad de origen y la de destino no pueden ser la misma.");
        var origen = await ciudades.ObtenerPorIdAsync(dto.IdCiudadOrigen)
            ?? throw new NotFoundException($"No existe la ciudad de origen {dto.IdCiudadOrigen}.");
        var destino = await ciudades.ObtenerPorIdAsync(dto.IdCiudadDestino)
            ?? throw new NotFoundException($"No existe la ciudad de destino {dto.IdCiudadDestino}.");
        // Los viajes de la flota son interdepartamentales.
        if (origen.IdDepartamento == destino.IdDepartamento)
            throw new BadRequestException(
                $"La ruta debe unir departamentos distintos: {origen.Nombre} y {destino.Nombre} " +
                $"están en {origen.Departamento.Nombre}.");
        if (await repo.ExisteTramoAsync(dto.IdCiudadOrigen, dto.IdCiudadDestino, excluirId))
            throw new ConflictException("Ya existe una ruta con ese origen y destino.");
        return ValidarParadas(dto, origen.Nombre, destino.Nombre, actuales);
    }

    /// <summary>
    /// Paradas de paso: nombre único (sin distinguir mayúsculas), distinto del origen y el destino, y
    /// minutos distintos entre 1 y el tiempo de la ruta. Se numeran por los minutos.
    /// </summary>
    private static List<RutaParada> ValidarParadas(RutaSaveDto dto, string origen, string destino, IEnumerable<RutaParada> actuales)
    {
        var paradas = dto.Paradas is null
            ? actuales.Select(p => (p.Nombre, p.MinutosDesdeOrigen)).ToList()
            : dto.Paradas.Select(p => (Nombre: string.Join(' ', (p.Nombre ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)), p.MinutosDesdeOrigen)).ToList();

        if (paradas.Count > RutaSaveDto.MaxParadas)
            throw new BadRequestException($"Una ruta admite hasta {RutaSaveDto.MaxParadas} paradas.");
        var nombres = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var minutos = new HashSet<int>();
        foreach (var (nombre, min) in paradas)
        {
            if (nombre.Length < 2)
                throw new BadRequestException("Cada parada necesita un nombre.");
            if (string.Equals(nombre, origen, StringComparison.CurrentCultureIgnoreCase) || string.Equals(nombre, destino, StringComparison.CurrentCultureIgnoreCase))
                throw new BadRequestException($"'{nombre}' es el origen o el destino de la ruta, no una parada.");
            if (!nombres.Add(nombre))
                throw new BadRequestException($"La parada '{nombre}' está repetida.");
            if (min < 1 || min >= dto.TiempoEstimadoMin)
                throw new BadRequestException(
                    $"La parada '{nombre}' tiene que estar entre 1 y {dto.TiempoEstimadoMin - 1} minutos de la salida " +
                    $"(el viaje dura {dto.TiempoEstimadoMin} min).");
            if (!minutos.Add(min))
                throw new BadRequestException($"Dos paradas no pueden estar a los mismos {min} minutos de la salida.");
        }
        return paradas.OrderBy(p => p.MinutosDesdeOrigen)
            .Select((p, i) => new RutaParada { Orden = (byte)(i + 1), Nombre = p.Nombre, MinutosDesdeOrigen = p.MinutosDesdeOrigen })
            .ToList();
    }

    private static void Copiar(RutaSaveDto dto, Ruta r, List<RutaParada> paradas)
    {
        // Se reemplazan solo si cambian, para no borrar y reinsertar las mismas filas en cada edición.
        var iguales = r.Paradas.Count == paradas.Count && r.Paradas.OrderBy(p => p.Orden)
            .Zip(paradas, (a, b) => a.Orden == b.Orden && a.Nombre == b.Nombre && a.MinutosDesdeOrigen == b.MinutosDesdeOrigen).All(x => x);
        if (!iguales)
        {
            r.Paradas.Clear();
            r.Paradas.AddRange(paradas);
        }

        r.IdCiudadOrigen = dto.IdCiudadOrigen;
        r.IdCiudadDestino = dto.IdCiudadDestino;
        r.DistanciaKm = dto.DistanciaKm;
        r.TiempoEstimadoMin = dto.TiempoEstimadoMin;
        r.Activo = dto.Activo;
    }

    private async Task<Ruta> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe la ruta {id}.");
}

public class HorarioService(IHorarioRepository repo, IRutaRepository rutas) : IHorarioService
{
    public async Task<List<HorarioDto>> ListarAsync(int? idRuta) =>
        (await repo.ListarAsync(idRuta)).Select(h => h.ToDto()).ToList();

    public async Task<HorarioDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<HorarioDto> CrearAsync(HorarioSaveDto dto)
    {
        await Validar(dto, null);
        var h = new Horario();
        Copiar(dto, h);
        await repo.AgregarAsync(h);
        await repo.GuardarCambiosAsync();
        return (await Buscar(h.IdHorario)).ToDto();
    }

    public async Task<HorarioDto> ActualizarAsync(int id, HorarioSaveDto dto)
    {
        var h = await Buscar(id);
        await Validar(dto, id);
        Copiar(dto, h);
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        repo.Eliminar(await Buscar(id));
        await repo.GuardarCambiosAsync();
    }

    private async Task Validar(HorarioSaveDto dto, int? excluirId)
    {
        if (await rutas.ObtenerPorIdAsync(dto.IdRuta) is null)
            throw new NotFoundException($"No existe la ruta {dto.IdRuta}.");
        if (dto.HoraSalida == dto.HoraLlegada)
            throw new BadRequestException("La hora de llegada no puede ser igual a la de salida.");

        var invalidos = dto.Dias.Select(d => d.Trim().ToUpperInvariant()).Except(Dias.Validos).ToList();
        if (invalidos.Count > 0)
            throw new BadRequestException(
                $"Días inválidos: {string.Join(", ", invalidos)}. Use {string.Join(", ", Dias.Validos)}.");
        if (dto.Dias.Count == 0)
            throw new BadRequestException("El horario debe operar al menos un día de la semana.");

        if (await repo.ExisteSalidaAsync(dto.IdRuta, dto.HoraSalida, excluirId))
            throw new ConflictException($"La ruta ya tiene un horario con salida a las {dto.HoraSalida:HH\\:mm}.");
    }

    private static void Copiar(HorarioSaveDto dto, Horario h)
    {
        h.IdRuta = dto.IdRuta;
        h.HoraSalida = dto.HoraSalida;
        h.HoraLlegada = dto.HoraLlegada;
        Dias.Aplicar(h, dto.Dias);
        h.Activo = dto.Activo;
    }

    private async Task<Horario> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el horario {id}.");
}

public class TipoServicioService(ITipoServicioRepository repo) : ITipoServicioService
{
    public async Task<List<TipoServicioDto>> ListarAsync() =>
        (await repo.ListarAsync()).Select(t => t.ToDto()).ToList();

    public async Task<TipoServicioDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<TipoServicioDto> CrearAsync(TipoServicioSaveDto dto)
    {
        var nombre = dto.Nombre.Trim().ToUpperInvariant();
        if (await repo.ExisteNombreAsync(nombre))
            throw new ConflictException($"Ya existe el tipo de servicio '{nombre}'.");

        var t = new TipoServicio { Nombre = nombre, Descripcion = dto.Descripcion?.Trim() };
        await repo.AgregarAsync(t);
        await repo.GuardarCambiosAsync();
        return t.ToDto();
    }

    public async Task<TipoServicioDto> ActualizarAsync(int id, TipoServicioSaveDto dto)
    {
        var t = await Buscar(id);
        var nombre = dto.Nombre.Trim().ToUpperInvariant();
        if (await repo.ExisteNombreAsync(nombre, id))
            throw new ConflictException($"Ya existe el tipo de servicio '{nombre}'.");

        t.Nombre = nombre;
        t.Descripcion = dto.Descripcion?.Trim();
        await repo.GuardarCambiosAsync();
        return t.ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var t = await Buscar(id);
        var (buses, tarifas) = await repo.ContarUsoAsync(id);
        if (buses + tarifas > 0)
            throw new ConflictException(
                $"El tipo de servicio '{t.Nombre}' está en uso ({buses} bus(es), {tarifas} tarifa(s)).");

        repo.Eliminar(t);
        await repo.GuardarCambiosAsync();
    }

    private async Task<TipoServicio> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el tipo de servicio {id}.");
}

public class TarifaService(ITarifaRepository repo, IRutaRepository rutas, ITipoServicioRepository tipos) : ITarifaService
{
    public async Task<List<TarifaDto>> ListarAsync(int? idRuta, int? idTipoServicio) =>
        (await repo.ListarAsync(idRuta, idTipoServicio)).Select(t => t.ToDto()).ToList();

    public async Task<TarifaDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<TarifaDto> ObtenerVigenteAsync(int idRuta, int idTipoServicio, DateOnly? fecha)
    {
        var ruta = await rutas.ObtenerPorIdAsync(idRuta)
                   ?? throw new NotFoundException($"No existe la ruta {idRuta}.");
        if (!ruta.Activo)
            throw new NotFoundException($"La ruta {ruta.CiudadOrigen.Nombre} - {ruta.CiudadDestino.Nombre} está inactiva.");
        var tipo = await tipos.ObtenerPorIdAsync(idTipoServicio)
                   ?? throw new NotFoundException($"No existe el tipo de servicio {idTipoServicio}.");

        var dia = fecha ?? DateOnly.FromDateTime(DateTime.Today);
        var tarifa = await repo.ObtenerVigenteAsync(idRuta, idTipoServicio, dia)
                     ?? throw new NotFoundException(
                         $"No hay tarifa {tipo.Nombre} vigente al {dia:yyyy-MM-dd} para " +
                         $"{ruta.CiudadOrigen.Nombre} - {ruta.CiudadDestino.Nombre}.");
        return tarifa.ToDto();
    }

    public async Task<TarifaDto> CrearAsync(TarifaSaveDto dto)
    {
        await Validar(dto, null);
        var t = new Tarifa();
        Copiar(dto, t);
        await repo.AgregarAsync(t);
        await repo.GuardarCambiosAsync();
        return (await Buscar(t.IdTarifa)).ToDto();
    }

    public async Task<TarifaDto> ActualizarAsync(int id, TarifaSaveDto dto)
    {
        var t = await Buscar(id);
        await Validar(dto, id);
        Copiar(dto, t);
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        repo.Eliminar(await Buscar(id));
        await repo.GuardarCambiosAsync();
    }

    private async Task Validar(TarifaSaveDto dto, int? excluirId)
    {
        if (await rutas.ObtenerPorIdAsync(dto.IdRuta) is null)
            throw new NotFoundException($"No existe la ruta {dto.IdRuta}.");
        if (await tipos.ObtenerPorIdAsync(dto.IdTipoServicio) is null)
            throw new NotFoundException($"No existe el tipo de servicio {dto.IdTipoServicio}.");
        if (dto.VigenteHasta is { } hasta && hasta < dto.VigenteDesde)
            throw new BadRequestException("La fecha de fin de vigencia no puede ser anterior a la de inicio.");

        var solapada = await repo.BuscarSolapadaAsync(dto.IdRuta, dto.IdTipoServicio, dto.VigenteDesde, dto.VigenteHasta, excluirId);
        if (solapada is not null)
            throw new ConflictException(
                $"El período se solapa con la tarifa {solapada.IdTarifa} " +
                $"({solapada.VigenteDesde:yyyy-MM-dd} a {(solapada.VigenteHasta?.ToString("yyyy-MM-dd") ?? "sin fin")}). " +
                "Cierre su vigencia primero.");
    }

    private static void Copiar(TarifaSaveDto dto, Tarifa t)
    {
        t.IdRuta = dto.IdRuta;
        t.IdTipoServicio = dto.IdTipoServicio;
        t.Precio = dto.Precio;
        t.VigenteDesde = dto.VigenteDesde;
        t.VigenteHasta = dto.VigenteHasta;
    }

    private async Task<Tarifa> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe la tarifa {id}.");
}
