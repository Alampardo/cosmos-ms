using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Pagos.Exceptions;
using Microsoft.Extensions.Options;

namespace Cosmos.Pagos.Pasarelas;

/// <summary>
/// Integración con Libélula (https://api.libelula.bo). Estructura lista pero INACTIVA: se activa con
/// Pasarela:Activa = "Libelula" y Pasarela:Libelula:AppKey. Libélula avisa al callback_url con
/// ?transaction_id=...&amp;identificador=...; ese aviso solo dispara <see cref="VerificarAsync"/>.
/// </summary>
public class PasarelaLibelula(HttpClient http, IOptions<LibelulaOptions> opciones, ILogger<PasarelaLibelula> logger) : IPasarelaPago
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new BoolFlexible() }
    };

    /// <summary>Acepta true/false, 0/1 y "0"/"1"/"true" (las APIs no siempre usan booleanos JSON).</summary>
    private sealed class BoolFlexible : JsonConverter<bool>
    {
        public override bool Read(ref Utf8JsonReader r, Type t, JsonSerializerOptions o) => r.TokenType switch
        {
            JsonTokenType.True => true,
            JsonTokenType.False => false,
            JsonTokenType.Number => r.GetInt32() != 0,
            JsonTokenType.String => r.GetString() is "1" or "true" or "True",
            _ => false
        };
        public override void Write(Utf8JsonWriter w, bool v, JsonSerializerOptions o) => w.WriteBooleanValue(v);
    }

    public string Nombre => "LIBELULA";

    public async Task<CobroGenerado> GenerarCobroAsync(SolicitudCobro s, CancellationToken ct = default)
    {
        var cuerpo = new RegistrarDeudaRequest
        {
            AppKey = opciones.Value.AppKey,
            Identificador = s.Identificador,
            CallbackUrl = s.CallbackUrl,
            UrlRetorno = s.UrlRetorno,
            Descripcion = s.Descripcion,
            Moneda = s.Moneda,
            EmailCliente = s.Cliente.Email,
            NombreCliente = s.Cliente.Nombres,
            ApellidoCliente = s.Cliente.Apellidos,
            Ci = s.Cliente.Documento,
            LineasDetalleDeuda = s.Lineas.Select(l => new LineaDeuda
            {
                Concepto = l.Concepto,
                Cantidad = l.Cantidad,
                CostoUnitario = l.CostoUnitario,
                DescuentoUnitario = l.DescuentoUnitario
            }).ToList()
        };

        var resp = await Enviar<RegistrarDeudaResponse>(opciones.Value.RutaRegistrar, cuerpo, ct);
        if (resp.Error || string.IsNullOrEmpty(resp.IdTransaccion))
            throw new ServicioExternoException($"Libélula no registró la deuda: {resp.Mensaje ?? "sin detalle"}.");

        return new CobroGenerado(resp.IdTransaccion, resp.UrlPasarelaPagos ?? "", resp.QrSimpleUrl ?? "", resp.CodigoRecaudacion);
    }

    public async Task<EstadoCobro> VerificarAsync(string identificador, string? idTransaccion, CancellationToken ct = default)
    {
        var resp = await Enviar<ConsultarDeudaResponse>(opciones.Value.RutaConsultar,
            new ConsultarDeudaRequest { AppKey = opciones.Value.AppKey, Identificador = identificador }, ct);
        if (resp.Error)
            throw new ServicioExternoException($"Libélula no informó el estado de la deuda: {resp.Mensaje ?? "sin detalle"}.");

        var estado = resp.Pagado == true ? EstadoTransaccion.Pagada
                   : resp.Estado?.ToUpperInvariant() is "RECHAZADO" or "ANULADO" ? EstadoTransaccion.Rechazada
                   : EstadoTransaccion.Pendiente;
        return new EstadoCobro(estado, resp.MontoPagado, resp.FechaPago, resp.Mensaje);
    }

    private async Task<T> Enviar<T>(string ruta, object cuerpo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opciones.Value.AppKey))
            throw new ServicioExternoException("Pasarela Libélula sin credenciales (Pasarela:Libelula:AppKey).");
        HttpResponseMessage r;
        try
        {
            r = await http.PostAsJsonAsync(ruta, cuerpo, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new ServicioExternoException("Libélula no está disponible en este momento.");
        }
        using (r)
        {
            if (!r.IsSuccessStatusCode)
            {
                logger.LogWarning("Libélula respondió {Status} en {Ruta}", (int)r.StatusCode, ruta);
                throw new ServicioExternoException($"Libélula respondió {(int)r.StatusCode}.");
            }
            return (await r.Content.ReadFromJsonAsync<T>(Json, ct))!;
        }
    }

    // ------------------------------------------------------------ contrato JSON de Libélula

    public class RegistrarDeudaRequest
    {
        [JsonPropertyName("appkey")] public string AppKey { get; set; } = "";
        [JsonPropertyName("identificador")] public string Identificador { get; set; } = "";
        [JsonPropertyName("callback_url")] public string CallbackUrl { get; set; } = "";
        [JsonPropertyName("url_retorno")] public string UrlRetorno { get; set; } = "";
        [JsonPropertyName("descripcion")] public string Descripcion { get; set; } = "";
        [JsonPropertyName("moneda")] public string Moneda { get; set; } = "BOB";
        [JsonPropertyName("email_cliente")] public string? EmailCliente { get; set; }
        [JsonPropertyName("nombre_cliente")] public string NombreCliente { get; set; } = "";
        [JsonPropertyName("apellido_cliente")] public string ApellidoCliente { get; set; } = "";
        [JsonPropertyName("ci")] public string Ci { get; set; } = "";
        [JsonPropertyName("lineas_detalle_deuda")] public List<LineaDeuda> LineasDetalleDeuda { get; set; } = [];
    }

    public class LineaDeuda
    {
        [JsonPropertyName("concepto")] public string Concepto { get; set; } = "";
        [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
        [JsonPropertyName("costo_unitario")] public decimal CostoUnitario { get; set; }
        [JsonPropertyName("descuento_unitario")] public decimal DescuentoUnitario { get; set; }
    }

    public class RegistrarDeudaResponse
    {
        [JsonPropertyName("error")] public bool Error { get; set; }
        [JsonPropertyName("mensaje")] public string? Mensaje { get; set; }
        [JsonPropertyName("url_pasarela_pagos")] public string? UrlPasarelaPagos { get; set; }
        [JsonPropertyName("id_transaccion")] public string? IdTransaccion { get; set; }
        [JsonPropertyName("codigo_recaudacion")] public string? CodigoRecaudacion { get; set; }
        [JsonPropertyName("qr_simple_url")] public string? QrSimpleUrl { get; set; }
    }

    public class ConsultarDeudaRequest
    {
        [JsonPropertyName("appkey")] public string AppKey { get; set; } = "";
        [JsonPropertyName("identificador")] public string Identificador { get; set; } = "";
    }

    /// <summary>Campos supuestos: confirmar con la documentación de Libélula (ver LibelulaOptions.RutaConsultar).</summary>
    public class ConsultarDeudaResponse
    {
        [JsonPropertyName("error")] public bool Error { get; set; }
        [JsonPropertyName("mensaje")] public string? Mensaje { get; set; }
        [JsonPropertyName("pagado")] public bool? Pagado { get; set; }
        [JsonPropertyName("estado")] public string? Estado { get; set; }
        [JsonPropertyName("monto_pagado")] public decimal? MontoPagado { get; set; }
        [JsonPropertyName("fecha_pago")] public DateTime? FechaPago { get; set; }
    }
}
