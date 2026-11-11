namespace Cosmos.Catalogo.Controllers;

public static class Politicas
{
    /// <summary>Requiere el claim permiso = CATALOGO_GESTIONAR (emitido por Cosmos.Seguridad).</summary>
    public const string GestionarCatalogo = "GestionarCatalogo";
    public const string PermisoGestionar = "CATALOGO_GESTIONAR";
}
