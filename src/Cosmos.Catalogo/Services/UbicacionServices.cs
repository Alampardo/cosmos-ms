using Cosmos.Catalogo.DTOs;
using Cosmos.Catalogo.Exceptions;
using Cosmos.Catalogo.Models;
using Cosmos.Catalogo.Repositories.Interfaces;
using Cosmos.Catalogo.Services.Interfaces;

namespace Cosmos.Catalogo.Services;

public class DepartamentoService(IDepartamentoRepository repo) : IDepartamentoService
{
    public async Task<List<DepartamentoDto>> ListarAsync() =>
        (await repo.ListarAsync()).Select(d => d.ToDto()).ToList();

    public async Task<DepartamentoDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<DepartamentoDto> CrearAsync(DepartamentoSaveDto dto)
    {
        var nombre = dto.Nombre.Trim();
        if (await repo.ExisteNombreAsync(nombre))
            throw new ConflictException($"Ya existe el departamento '{nombre}'.");

        var d = new Departamento { Nombre = nombre };
        await repo.AgregarAsync(d);
        await repo.GuardarCambiosAsync();
        return d.ToDto();
    }

    public async Task<DepartamentoDto> ActualizarAsync(int id, DepartamentoSaveDto dto)
    {
        var d = await Buscar(id);
        var nombre = dto.Nombre.Trim();
        if (await repo.ExisteNombreAsync(nombre, id))
            throw new ConflictException($"Ya existe el departamento '{nombre}'.");

        d.Nombre = nombre;
        await repo.GuardarCambiosAsync();
        return d.ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var d = await Buscar(id);
        if (await repo.TieneCiudadesAsync(id))
            throw new ConflictException($"El departamento '{d.Nombre}' tiene ciudades registradas.");

        repo.Eliminar(d);
        await repo.GuardarCambiosAsync();
    }

    private async Task<Departamento> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe el departamento {id}.");
}

public class CiudadService(ICiudadRepository repo, IDepartamentoRepository departamentos) : ICiudadService
{
    public async Task<List<CiudadDto>> ListarAsync(int? idDepartamento) =>
        (await repo.ListarAsync(idDepartamento)).Select(c => c.ToDto()).ToList();

    public async Task<CiudadDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<CiudadDto> CrearAsync(CiudadSaveDto dto)
    {
        var nombre = dto.Nombre.Trim();
        await Validar(dto.IdDepartamento, nombre, null);

        var c = new Ciudad { IdDepartamento = dto.IdDepartamento, Nombre = nombre };
        await repo.AgregarAsync(c);
        await repo.GuardarCambiosAsync();
        return (await Buscar(c.IdCiudad)).ToDto();
    }

    public async Task<CiudadDto> ActualizarAsync(int id, CiudadSaveDto dto)
    {
        var c = await Buscar(id);
        var nombre = dto.Nombre.Trim();
        await Validar(dto.IdDepartamento, nombre, id);

        c.IdDepartamento = dto.IdDepartamento;
        c.Nombre = nombre;
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var c = await Buscar(id);
        if (await repo.EnUsoAsync(id))
            throw new ConflictException($"La ciudad '{c.Nombre}' es origen o destino de alguna ruta.");

        repo.Eliminar(c);
        await repo.GuardarCambiosAsync();
    }

    private async Task Validar(int idDepartamento, string nombre, int? excluirId)
    {
        if (await departamentos.ObtenerPorIdAsync(idDepartamento) is null)
            throw new NotFoundException($"No existe el departamento {idDepartamento}.");
        if (await repo.ExisteAsync(idDepartamento, nombre, excluirId))
            throw new ConflictException($"Ya existe la ciudad '{nombre}' en ese departamento.");
    }

    private async Task<Ciudad> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe la ciudad {id}.");
}
