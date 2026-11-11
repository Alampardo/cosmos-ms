using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Exceptions;
using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;

namespace Cosmos.Seguridad.Services;

public class PermisoService(IPermisoRepository permisos) : IPermisoService
{
    public async Task<List<PermisoDto>> ListarAsync() =>
        (await permisos.ListarAsync()).Select(p => p.ToDto()).ToList();

    public async Task<PermisoDto> ObtenerAsync(int id) => (await Buscar(id)).ToDto();

    public async Task<PermisoDto> CrearAsync(PermisoSaveDto dto)
    {
        var codigo = dto.Codigo.Trim().ToUpperInvariant();
        if (await permisos.ExisteCodigoAsync(codigo))
            throw new ConflictException($"Ya existe el permiso '{codigo}'.");

        var permiso = new Permiso { Codigo = codigo, Nombre = dto.Nombre.Trim(), Descripcion = dto.Descripcion?.Trim() };
        await permisos.AgregarAsync(permiso);
        await permisos.GuardarCambiosAsync();
        return permiso.ToDto();
    }

    public async Task<PermisoDto> ActualizarAsync(int id, PermisoSaveDto dto)
    {
        var permiso = await Buscar(id);
        var codigo = dto.Codigo.Trim().ToUpperInvariant();
        if (await permisos.ExisteCodigoAsync(codigo, id))
            throw new ConflictException($"Ya existe el permiso '{codigo}'.");

        permiso.Codigo = codigo;
        permiso.Nombre = dto.Nombre.Trim();
        permiso.Descripcion = dto.Descripcion?.Trim();
        await permisos.GuardarCambiosAsync();
        return permiso.ToDto();
    }

    public async Task EliminarAsync(int id)
    {
        var permiso = await Buscar(id);
        if (await permisos.EnUsoAsync(id))
            throw new ConflictException($"El permiso '{permiso.Codigo}' está asignado a uno o más roles; quítelo de ellos primero.");

        permisos.Eliminar(permiso);
        await permisos.GuardarCambiosAsync();
    }

    private async Task<Permiso> Buscar(int id) =>
        await permisos.ObtenerPorIdAsync(id)
        ?? throw new NotFoundException($"No existe el permiso {id}.");
}
