namespace Cosmos.Pagos.Pasarelas;

/// <summary>
/// Abstracción de la pasarela de pagos. El resto del servicio (controladores, servicios) depende
/// solo de esta interfaz; la implementación activa se elige por configuración (Pasarela:Activa).
/// </summary>
public interface IPasarelaPago
{
    /// <summary>SIMULADA | LIBELULA (se guarda en pago.pasarela).</summary>
    string Nombre { get; }

    /// <summary>Registra la deuda en la pasarela y devuelve cómo pagarla (QR, URL).</summary>
    Task<CobroGenerado> GenerarCobroAsync(SolicitudCobro solicitud, CancellationToken ct = default);

    /// <summary>
    /// Pregunta a la pasarela el estado REAL de la transacción. Es la única fuente de verdad: un aviso
    /// (callback) solo dispara esta verificación, nunca se da por bueno su contenido.
    /// </summary>
    Task<EstadoCobro> VerificarAsync(string identificador, string? idTransaccion, CancellationToken ct = default);
}

public record ClienteCobro(string Documento, string Nombres, string Apellidos, string? Email);

/// <summary>Una línea de la deuda (un boleto). En Libélula: lineas_detalle_deuda.</summary>
public record LineaCobro(string Concepto, int Cantidad, decimal CostoUnitario, decimal DescuentoUnitario);

public record SolicitudCobro(
    string Identificador,
    string Descripcion,
    decimal Monto,
    string Moneda,
    ClienteCobro Cliente,
    IReadOnlyList<LineaCobro> Lineas,
    string CallbackUrl,
    string UrlRetorno);

/// <param name="Qr">URL de la imagen del QR, o data URI (image/png;base64).</param>
public record CobroGenerado(string IdTransaccion, string UrlPasarela, string Qr, string? CodigoRecaudacion);

public enum EstadoTransaccion { Pendiente, Pagada, Rechazada }

public record EstadoCobro(EstadoTransaccion Estado, decimal? MontoPagado, DateTime? FechaPago, string? Detalle);

public class PasarelaOptions
{
    public const string Seccion = "Pasarela";
    /// <summary>Simulada | Libelula.</summary>
    public string Activa { get; set; } = "Simulada";
    /// <summary>URL pública (gateway) a la que la pasarela avisa: .../api/pasarela/callback</summary>
    public string CallbackUrl { get; set; } = "http://localhost:5000/api/pasarela/callback";
    /// <summary>Página del frontend a la que la pasarela devuelve al cliente.</summary>
    public string UrlRetorno { get; set; } = "http://localhost:4200/pagos/resultado";
    /// <summary>Base pública (gateway) donde se sirve la pantalla de la pasarela simulada.</summary>
    public string UrlPublicaSimulada { get; set; } = "http://localhost:5000";
}

public class LibelulaOptions
{
    public const string Seccion = "Pasarela:Libelula";
    public string BaseUrl { get; set; } = "https://api.libelula.bo/";
    public string AppKey { get; set; } = "";
    public string RutaRegistrar { get; set; } = "rest/deuda/registrar";
    /// <summary>
    /// Consulta del estado de una deuda por identificador. La especificación recibida no la incluye:
    /// CONFIRMAR la ruta y los campos con la documentación de Libélula antes de activar esta pasarela.
    /// </summary>
    public string RutaConsultar { get; set; } = "rest/deuda/consultar_deudas/por_identificador";
}
