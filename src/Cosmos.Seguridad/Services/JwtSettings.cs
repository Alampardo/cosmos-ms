namespace Cosmos.Seguridad.Services;

public class JwtSettings
{
    public const string Seccion = "Jwt";

    /// <summary>Clave simétrica HS256, mínimo 32 caracteres. El gateway usará la misma.</summary>
    public string Key { get; set; } = null!;
    public string Issuer { get; set; } = null!;
    public string Audience { get; set; } = null!;
    public int ExpiraMinutos { get; set; } = 120;
    /// <summary>Duración del token de invitado (compra sin cuenta): alcanza para reservar y pagar.</summary>
    public int InvitadoMinutos { get; set; } = 30;
}

/// <summary>
/// Compra sin cuenta. El invitado recibe un token corto con un id de usuario NEGATIVO y aleatorio
/// (no existe en la tabla usuario): Ventas y Pagos lo tratan como dueño de su reserva y su pago, y
/// otro invitado no los ve porque tiene otro id. Solo puede reservar y pagar con QR.
/// </summary>
public static class Invitado
{
    public const string Rol = "INVITADO";
    public static readonly string[] Permisos = ["VENTAS_CREAR", "PAGOS_REGISTRAR"];
    /// <summary>Política de límite de pedidos de POST /api/auth/invitado.</summary>
    public const string Limite = "invitado";
}

public class InvitadoOptions
{
    public const string Seccion = "Invitados";
    /// <summary>Tokens de invitado por IP cada <see cref="VentanaMinutos"/> (frena el bloqueo masivo de asientos).</summary>
    public int TokensPorIp { get; set; } = 10;
    public int VentanaMinutos { get; set; } = 10;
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
