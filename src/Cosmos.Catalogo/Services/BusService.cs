using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Exceptions;
using Cosmos.Catalogo.Models;
using Cosmos.Catalogo.Repositories.Interfaces;
using Cosmos.Catalogo.Services.Interfaces;

namespace Cosmos.Catalogo.Services;

public class BusService(IBusRepository repo, ITipoServicioRepository tipos) : IBusService
{
    public async Task<List<BusDto>> ListarAsync(int? idTipoServicio) =>
        (await repo.ListarAsync(idTipoServicio)).Select(b => b.ToDto()).ToList();

    public async Task<BusDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<BusDto> CrearAsync(BusSaveDto dto)
    {
        var (numero, placa) = Normalizar(dto);
        await Validar(dto, numero, placa, null);

        var b = new Bus();
        Copiar(dto, numero, placa, b);
        await repo.AgregarAsync(b);
        await repo.GuardarCambiosAsync();
        return (await Buscar(b.IdBus)).ToDto();
    }

    public async Task<BusDto> ActualizarAsync(int id, BusSaveDto dto)
    {
        var b = await Buscar(id);
        var (numero, placa) = Normalizar(dto);
        await Validar(dto, numero, placa, id);

        Copiar(dto, numero, placa, b);
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    /// <summary>
    /// Baja SIEMPRE lógica: el bus queda inactivo (con su plano intacto) y nunca se borra.
    /// Catálogo no pregunta a Ventas si el bus está en uso (eso crearía una dependencia
    /// circular): Ventas deja de ofrecer buses inactivos para viajes nuevos, y los viajes
    /// ya programados no se ven afectados porque copiaron el plano al crearse.
    /// Se reactiva con PUT activo = true. Idempotente.
    /// </summary>
    public async Task EliminarAsync(int id)
    {
        var bus = await Buscar(id);
        if (!bus.Activo) return;
        bus.Activo = false;
        await repo.GuardarCambiosAsync();
    }

    public async Task<PlanoDto> ObtenerPlanoAsync(int idBus)
    {
        var b = await Buscar(idBus);
        if (b.Plano is null)
            throw new NotFoundException($"El bus {b.NumeroInterno} todavía no tiene plano de asientos.");
        return b.ToPlanoDto();
    }

    /// <summary>
    /// Crea o reemplaza el plano. Los asientos que conservan número y posición
    /// mantienen su id; los demás se reemplazan.
    /// </summary>
    public async Task<PlanoDto> GuardarPlanoAsync(int idBus, PlanoSaveDto dto)
    {
        var b = await Buscar(idBus);
        ValidarPlano(dto);

        var plano = b.Plano ??= new PlanoAsientos();
        plano.Descripcion = dto.Descripcion?.Trim();
        plano.CantidadPisos = dto.CantidadPisos;

        var nuevos = dto.Asientos.ToDictionary(a => a.Numero);
        var aQuitar = plano.Asientos.Where(a =>
            !nuevos.TryGetValue(a.Numero, out var n) ||
            n.Piso != a.Piso || n.Fila != a.Fila || n.Columna != a.Columna).ToList();

        repo.EliminarAsientos(aQuitar);
        foreach (var a in aQuitar) plano.Asientos.Remove(a);

        var porNumero = plano.Asientos.ToDictionary(a => a.Numero);
        foreach (var n in dto.Asientos)
        {
            if (porNumero.TryGetValue(n.Numero, out var existente))
                existente.Ubicacion = n.Ubicacion; // misma posición: solo puede cambiar ventana/pasillo
            else
                plano.Asientos.Add(new Asiento
                {
                    Numero = n.Numero, Piso = n.Piso, Fila = n.Fila, Columna = n.Columna, Ubicacion = n.Ubicacion
                });
        }

        await repo.GuardarCambiosAsync();
        return (await Buscar(idBus)).ToPlanoDto();
    }

    // ------------------------------------------------------------------

    private static (string Numero, string Placa) Normalizar(BusSaveDto dto)
    {
        var placa = dto.Placa.Trim().ToUpperInvariant();
        if (!placa.Contains('-')) placa = $"{placa[..^3]}-{placa[^3..]}"; // 4521KTR -> 4521-KTR
        return (dto.NumeroInterno.Trim(), placa);
    }

    private async Task Validar(BusSaveDto dto, string numero, string placa, int? excluirId)
    {
        var maxAnio = DateTime.Today.Year + 1;
        if (dto.Anio < 1980 || dto.Anio > maxAnio)
            throw new BadRequestException($"El año debe estar entre 1980 y {maxAnio}.");
        if (await tipos.ObtenerPorIdAsync(dto.IdTipoServicio) is null)
            throw new NotFoundException($"No existe el tipo de servicio {dto.IdTipoServicio}.");
        if (await repo.ExisteNumeroInternoAsync(numero, excluirId))
            throw new ConflictException($"Ya existe un bus con número interno '{numero}'.");
        if (await repo.ExistePlacaAsync(placa, excluirId))
            throw new ConflictException($"Ya existe un bus con placa '{placa}'.");
    }

    private static void Copiar(BusSaveDto dto, string numero, string placa, Bus b)
    {
        b.NumeroInterno = numero;
        b.Placa = placa;
        b.Marca = dto.Marca.Trim();
        b.Modelo = dto.Modelo.Trim();
        b.Anio = dto.Anio;
        b.IdTipoServicio = dto.IdTipoServicio;
        b.Activo = dto.Activo;
    }

    private static void ValidarPlano(PlanoSaveDto dto)
    {
        var fueraDePiso = dto.Asientos.Where(a => a.Piso > dto.CantidadPisos).Select(a => a.Numero).ToList();
        if (fueraDePiso.Count > 0)
            throw new BadRequestException(
                $"Asientos en un piso mayor a {dto.CantidadPisos}: {string.Join(", ", fueraDePiso)}.");

        var numerosRepetidos = dto.Asientos.GroupBy(a => a.Numero).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (numerosRepetidos.Count > 0)
            throw new BadRequestException($"Números de asiento repetidos: {string.Join(", ", numerosRepetidos)}.");

        var posicionRepetida = dto.Asientos.GroupBy(a => (a.Piso, a.Fila, a.Columna)).FirstOrDefault(g => g.Count() > 1);
        if (posicionRepetida is not null)
            throw new BadRequestException(
                $"Los asientos {string.Join(", ", posicionRepetida.Select(a => a.Numero))} ocupan la misma posición " +
                $"(piso {posicionRepetida.Key.Piso}, fila {posicionRepetida.Key.Fila}, columna {posicionRepetida.Key.Columna}).");
    }

    private async Task<Bus> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el bus {id}.");
}
