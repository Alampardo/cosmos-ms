using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Exceptions;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using Cosmos.Ventas.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Cosmos.Ventas.Services;

/// <summary>
/// Gestión de clientes (quienes compran). Al reservar, Ventas ya registra o actualiza al cliente por su
/// documento; aquí el personal los busca, corrige sus datos de contacto, los registra por adelantado y elimina
/// los que nunca compraron. El documento es único: no puede haber dos clientes con el mismo.
/// </summary>
public class ClienteService(IClienteRepository repo) : IClienteService
{
    public Task<PaginaDto<ClienteFichaDto>> ListarAsync(string? texto, string? documento, Paginacion pagina) =>
        repo.ListarAsync(texto, documento, pagina);

    public async Task<ClienteFichaDto> ObtenerAsync(int id) =>
        await repo.ObtenerFichaAsync(id) ?? throw new NotFoundException($"No existe el cliente {id}.");

    public async Task<ClienteFichaDto> CrearAsync(ClienteGuardarDto dto)
    {
        var c = new Cliente { FechaRegistro = DateTime.Now };
        Copiar(dto, c);
        if (await repo.ExisteDocumentoAsync(c.Documento))
            throw new ConflictException($"Ya existe un cliente con el documento {c.Documento}.");
        repo.Agregar(c);
        await Guardar(c.Documento);
        return await ObtenerAsync(c.IdCliente);
    }

    public async Task<ClienteFichaDto> ActualizarAsync(int id, ClienteGuardarDto dto)
    {
        var c = await Buscar(id);
        Copiar(dto, c);
        if (await repo.ExisteDocumentoAsync(c.Documento, id))
            throw new ConflictException($"El documento {c.Documento} ya pertenece a otro cliente.");
        await Guardar(c.Documento);
        return await ObtenerAsync(id);
    }

    public async Task EliminarAsync(int id)
    {
        var c = await Buscar(id);
        if (await repo.TieneReservasAsync(id))
            throw new ConflictException(
                $"{c.Nombres} {c.Apellidos} tiene reservas o compras registradas: no se elimina para no perder su historia.");
        repo.Eliminar(c);
        await repo.GuardarCambiosAsync();
    }

    private static void Copiar(ClienteGuardarDto dto, Cliente c)
    {
        if (dto.FechaNacimiento is { } n)
        {
            var hoy = DateOnly.FromDateTime(DateTime.Now);
            if (n > hoy)
                throw new BadRequestException("La fecha de nacimiento no puede ser futura.");
            if (Edades.Calcular(n, hoy) > Edades.Maxima)
                throw new BadRequestException($"La fecha de nacimiento da más de {Edades.Maxima} años: revísela.");
        }
        c.FechaNacimiento = dto.FechaNacimiento;
        c.Documento = dto.Documento.Trim().ToUpperInvariant();
        c.Nombres = dto.Nombres.Trim();
        c.Apellidos = dto.Apellidos.Trim();
        c.Telefono = string.IsNullOrWhiteSpace(dto.Telefono) ? null : dto.Telefono.Trim();
        c.Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim().ToLowerInvariant();
    }

    /// <summary>
    /// La verificación previa del documento no cubre dos altas simultáneas: el índice único de la base es la
    /// barrera final y su error se informa como conflicto con un mensaje claro.
    /// </summary>
    private async Task Guardar(string documento)
    {
        try { await repo.GuardarCambiosAsync(); }
        catch (DbUpdateException e) when (e.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
        {
            throw new ConflictException($"Ya existe un cliente con el documento {documento}.");
        }
    }

    private async Task<Cliente> Buscar(int id) =>
        await repo.ObtenerAsync(id) ?? throw new NotFoundException($"No existe el cliente {id}.");
}
