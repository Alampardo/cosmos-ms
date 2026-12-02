namespace Cosmos.Seguridad.Services;

public class JwtSettings
{
    public const string Seccion = "Jwt";

    /// <summary>Clave simétrica HS256, mínimo 32 caracteres. El gateway usará la misma.</summary>
    public string Key { get; set; } = null!;
    public string Issuer { get; set; } = null!;
    public string Audience { get; set; } = null!;
    public int ExpiraMinutos { get; set; } = 120;
}

/// <summary>Bloqueo de cuentas por intentos fallidos de inicio de sesión (sección "BloqueoCuenta").</summary>
public class BloqueoCuentaSettings
{
    public const string Seccion = "BloqueoCuenta";

    /// <summary>Intentos fallidos seguidos que bloquean la cuenta.</summary>
    public int IntentosMaximos { get; set; } = 3;
    public int MinutosBloqueo { get; set; } = 15;
}

/// <summary>Códigos de permiso que este servicio usa directamente.</summary>
public static class PermisosSistema
{
    public const string GestionarSeguridad = "SEGURIDAD_GESTIONAR";
}

/// <summary>Nombres de claims que emite el token.</summary>
public static class CosmosClaims
{
    public const string Username = "username";
    public const string Nombre = "nombre";
    public const string Rol = "role";
    public const string Permiso = "permiso";
    /// <summary>Sucursal del usuario (solo si tiene una).</summary>
    public const string Sucursal = "sucursal";
}
