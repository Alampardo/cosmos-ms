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
        switch (await repo.EnUsoAsync(id))
        {
            case "ruta": throw new ConflictException($"La ciudad '{c.Nombre}' es origen o destino de alguna ruta.");
            case "sucursal": throw new ConflictException($"La ciudad '{c.Nombre}' tiene sucursales.");
        }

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

/// <summary>
/// Sucursales (terminales u oficinas de venta). El usuario de Seguridad guarda el NOMBRE de su sucursal y
/// Ventas lo copia en cada venta: por eso el nombre no se cambia y no hay baja física, solo desactivar.
/// </summary>
public class SucursalService(ISucursalRepository repo, ICiudadRepository ciudades) : ISucursalService
{
    public async Task<List<SucursalDto>> ListarAsync(bool soloActivas) =>
        (await repo.ListarAsync(soloActivas)).Select(s => s.ToDto()).ToList();

    public async Task<SucursalDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<SucursalDto> CrearAsync(SucursalSaveDto dto)
    {
        var nombre = Normalizar(dto.Nombre);
        if (await repo.ExisteNombreAsync(nombre))
            throw new ConflictException($"Ya existe la sucursal '{nombre}'.");
        await ValidarCiudad(dto.IdCiudad);
        var s = new Sucursal { Nombre = nombre };
        Copiar(dto, s);
        await repo.AgregarAsync(s);
        await repo.GuardarCambiosAsync();
        return (await Buscar(s.IdSucursal)).ToDto();
    }

    public async Task<SucursalDto> ActualizarAsync(int id, SucursalSaveDto dto)
    {
        var s = await Buscar(id);
        if (!string.Equals(Normalizar(dto.Nombre), s.Nombre, StringComparison.Ordinal))
            throw new BadRequestException(
                $"El nombre de una sucursal no se cambia: los usuarios y las ventas guardan '{s.Nombre}'. " +
                "Cree una sucursal nueva y desactive esta.");
        await ValidarCiudad(dto.IdCiudad);
        Copiar(dto, s);
        await repo.GuardarCambiosAsync();
        return (await Buscar(id)).ToDto();
    }

    /// <summary>Espacios internos repetidos fuera: "Terminal  Santa Cruz" y "Terminal Santa Cruz" son la misma.</summary>
    private static string Normalizar(string nombre) => string.Join(' ', nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private async Task ValidarCiudad(int idCiudad)
    {
        if (await ciudades.ObtenerPorIdAsync(idCiudad) is null)
            throw new NotFoundException($"No existe la ciudad {idCiudad}.");
    }

    private static void Copiar(SucursalSaveDto dto, Sucursal s)
    {
        s.IdCiudad = dto.IdCiudad;
        s.Direccion = string.IsNullOrWhiteSpace(dto.Direccion) ? null : dto.Direccion.Trim();
        s.Activo = dto.Activo;
    }

    private async Task<Sucursal> Buscar(int id) =>
        await repo.ObtenerPorIdAsync(id) ?? throw new NotFoundException($"No existe la sucursal {id}.");
}
