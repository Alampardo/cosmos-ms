namespace Cosmos.Ventas.Controllers;

public static class Politicas
{
    /// <summary>Programar viajes: permiso VIAJES_PROGRAMAR.</summary>
    public const string ProgramarViajes = "ProgramarViajes";
    /// <summary>Vender boletos (reservar asientos): permiso VENTAS_CREAR (vendedores y pasajeros).</summary>
    public const string Vender = "Vender";
    /// <summary>
    /// Confirmación directa sin pasar por Pagos (venta en ventanilla con efectivo): permiso
    /// VENTAS_EFECTIVO (en los datos iniciales, ADMIN y VENDEDOR). Un PASAJERO no puede confirmar sin pagar.
    /// </summary>
    public const string ConfirmarDirecto = "ConfirmarDirecto";
    /// <summary>Anular boletos vendidos: permiso VENTAS_ANULAR.</summary>
    public const string Anular = "Anular";
    /// <summary>Gestión de clientes (buscar, registrar, corregir y eliminar): permiso CLIENTES_GESTIONAR.</summary>
    public const string GestionarClientes = "GestionarClientes";
}
