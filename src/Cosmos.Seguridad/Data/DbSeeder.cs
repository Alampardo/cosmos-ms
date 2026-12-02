using Cosmos.Seguridad.Models;
using Cosmos.Seguridad.Repositories.Interfaces;
using Cosmos.Seguridad.Services.Interfaces;

namespace Cosmos.Seguridad.Data;

/// <summary>
/// Crea el usuario administrador inicial si la tabla usuario está vacía.
/// Se hace aquí y no en el script SQL para que la contraseña quede con hash BCrypt.
/// </summary>
public static class DbSeeder
{
    public static async Task SembrarAdminAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
        var cfg = sp.GetRequiredService<IConfiguration>().GetSection("SeedAdmin");

        try
        {
            var usuarios = sp.GetRequiredService<IUsuarioRepository>();
            if (await usuarios.ExisteAlgunoAsync()) return;

            var rolAdmin = await sp.GetRequiredService<IRolRepository>().ObtenerPorNombreAsync("ADMIN");
            if (rolAdmin is null)
            {
                log.LogWarning("No existe el rol ADMIN; ejecute db/db_cosmos_seguridad.sql.");
                return;
            }

            var admin = new Usuario
            {
                Nombre = "Administrador",
                Apellido = "Cosmos",
                Email = cfg["Email"] ?? "admin@flotacosmos.bo",
                Username = cfg["Username"] ?? "admin",
                PasswordHash = sp.GetRequiredService<IPasswordHasher>().Hash(cfg["Password"] ?? "Admin123*"),
                // Una de las sucursales del catálogo: sin sucursal no se puede cobrar en efectivo en ventanilla.
                Sucursal = cfg["Sucursal"] ?? "Terminal Santa Cruz",
            };
            foreach (var rp in rolAdmin.RolPermisos)
                admin.RolPermisoUsuarios.Add(new RolPermisoUsuario { IdRolPermiso = rp.IdRolPermiso });

            await usuarios.AgregarAsync(admin);
            await usuarios.GuardarCambiosAsync();
            log.LogInformation("Usuario administrador '{Username}' creado.", admin.Username);
        }
        catch (Exception ex)
        {
            // No se detiene el servicio: Swagger sigue disponible y el error queda visible.
            log.LogError(ex, "No se pudo sembrar el admin. ¿Está MySQL encendido y creada db_cosmos_seguridad?");
        }
    }
}
