using Cosmos.Seguridad.DTOs;
using Cosmos.Seguridad.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Cosmos.Seguridad.Controllers;

[ApiController]
[Route("api/usuarios")]
[Authorize(Policy = Politicas.GestionarSeguridad)]
public class UsuariosController(IUsuarioService service) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<UsuarioDto>>> Listar() => Ok(await service.ListarAsync());

    [HttpGet("{id:int}")]
    public async Task<ActionResult<UsuarioDto>> Obtener(int id) => Ok(await service.ObtenerAsync(id));

    [HttpPost]
    public async Task<ActionResult<UsuarioDto>> Crear(UsuarioCreateDto dto)
    {
        var creado = await service.CrearAsync(dto);
        return CreatedAtAction(nameof(Obtener), new { id = creado.IdUsuario }, creado);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<UsuarioDto>> Actualizar(int id, UsuarioUpdateDto dto) =>
        Ok(await service.ActualizarAsync(id, dto, User.IdUsuario()));

    [HttpPut("{id:int}/password")]
    public async Task<IActionResult> CambiarPassword(int id, CambiarPasswordDto dto)
    {
        await service.CambiarPasswordAsync(id, dto);
        return NoContent();
    }

    /// <summary>Reemplaza los roles del usuario por los indicados.</summary>
    [HttpPut("{id:int}/roles")]
    public async Task<ActionResult<UsuarioDto>> AsignarRoles(int id, AsignarRolesDto dto) =>
        Ok(await service.AsignarRolesAsync(id, dto));

    /// <summary>Estado (concedido/revocado) de cada permiso de cada rol del usuario.</summary>
    [HttpGet("{id:int}/accesos")]
    public async Task<ActionResult<List<AccesoUsuarioDto>>> Accesos(int id) =>
        Ok(await service.ListarAccesosAsync(id));

    /// <summary>Revoca a este usuario un permiso de uno de sus roles (el rol y los demás usuarios no cambian).</summary>
    [HttpPost("{id:int}/accesos/revocar")]
    public async Task<ActionResult<List<AccesoUsuarioDto>>> Revocar(int id, AccesoRefDto dto) =>
        Ok(await service.CambiarAccesoAsync(id, dto, conceder: false, User.IdUsuario()));

    /// <summary>Vuelve a conceder a este usuario un permiso de uno de sus roles que se le había revocado.</summary>
    [HttpPost("{id:int}/accesos/conceder")]
    public async Task<ActionResult<List<AccesoUsuarioDto>>> Conceder(int id, AccesoRefDto dto) =>
        Ok(await service.CambiarAccesoAsync(id, dto, conceder: true, User.IdUsuario()));

    /// <summary>Quita el bloqueo por intentos fallidos de inicio de sesión.</summary>
    [HttpPost("{id:int}/desbloquear")]
    public async Task<ActionResult<UsuarioDto>> Desbloquear(int id) => Ok(await service.DesbloquearAsync(id));

    /// <summary>Baja lógica: el usuario queda inactivo y ya no puede iniciar sesión.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Desactivar(int id)
    {
        await service.DesactivarAsync(id, User.IdUsuario());
        return NoContent();
    }
}
