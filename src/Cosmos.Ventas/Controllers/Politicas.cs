namespace Cosmos.Ventas.Controllers;

public static class Politicas
{
    /// <summary>Programar viajes: permiso CATALOGO_GESTIONAR (operación de la empresa).</summary>
    public const string ProgramarViajes = "ProgramarViajes";
    /// <summary>Reservar asientos: permiso VENTAS_CREAR (vendedores y pasajeros).</summary>
    public const string Vender = "Vender";
    /// <summary>
    /// Confirmación directa sin pasar por Pagos (venta en ventanilla con efectivo):
    /// VENTAS_CREAR y rol ADMIN o VENDEDOR. Un PASAJERO no puede confirmar sin pagar.
    /// </summary>
    public const string ConfirmarDirecto = "ConfirmarDirecto";
}
