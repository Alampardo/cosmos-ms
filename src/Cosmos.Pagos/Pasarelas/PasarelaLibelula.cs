using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cosmos.Pagos.Exceptions;
using Microsoft.Extensions.Options;

namespace Cosmos.Pagos.Pasarelas;

/// <summary>
/// Pasarela real Libélula, según su guía de integración (v2.7). Se activa con Pasarela:Proveedor = "Libelula"
/// y la variable de entorno LIBELULA_APPKEY.
/// <list type="bullet">
/// <item>REGISTRAR DEUDA (POST rest/deuda/registrar) devuelve url_pasarela_pagos, id_transaccion y
/// qr_simple_url (más codigo_recaudacion si el comercio lo tiene).</item>
/// <item>PAGO EXITOSO: Libélula hace un GET al callback_url agregando ?transaction_id=... Como no manda
/// el identificador, se lo incluye en el propio callback_url al registrar la deuda (la guía lo muestra así).</item>
/// <item>El aviso NO se cree: <see cref="VerificarAsync"/> consulta CONSULTAR PAGOS (POST
/// rest/deuda/consultar_pagos, por rango de fechas) y busca el pago con ese identificador e id_transaccion.</item>
/// </list>
/// </summary>
public class PasarelaLibelula(HttpClient http, IOptions<LibelulaOptions> opciones, ILogger<PasarelaLibelula> logger) : IPasarelaPago
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        Converters = { new BoolFlexible() }
    };

    /// <summary>Acepta true/false, 0/1 y "0"/"1"/"true": Libélula responde "error": 0 en unos servicios y false en otros.</summary>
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

    /// <summary>Formato de fechas de Libélula: "yyyy-MM-dd HH:mm:ss" (hora de Bolivia).</summary>
    private const string FormatoFecha = "yyyy-MM-dd HH:mm:ss";

    public string Nombre => "LIBELULA";

    public async Task<CobroGenerado> GenerarCobroAsync(SolicitudCobro s, CancellationToken ct = default)
    {
        var cuerpo = new RegistrarDeudaRequest
        {
            AppKey = opciones.Value.AppKey,
            Identificador = s.Identificador,
            CallbackUrl = ConParametro(s.CallbackUrl, "identificador", s.Identificador),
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

        logger.LogInformation("Deuda {Identificador} registrada en Libélula: transacción {IdTransaccion}", s.Identificador, resp.IdTransaccion);
        return new CobroGenerado(resp.IdTransaccion, resp.UrlPasarelaPagos ?? "", resp.QrSimpleUrl ?? "", resp.CodigoRecaudacion);
    }

    public async Task<EstadoCobro> VerificarAsync(string identificador, string? idTransaccion, DateTime registrado, CancellationToken ct = default)
    {
        // Rango amplio (un día antes del registro hasta mañana): un pago tardío también debe encontrarse.
        var resp = await Enviar<ConsultarPagosResponse>(opciones.Value.RutaConsultar, new ConsultarPagosRequest
        {
            AppKey = opciones.Value.AppKey,
            FechaInicial = registrado.AddDays(-1).ToString(FormatoFecha, CultureInfo.InvariantCulture),
            FechaFinal = DateTime.Now.AddDays(1).ToString(FormatoFecha, CultureInfo.InvariantCulture)
        }, ct);
        if (resp.Error)
            throw new ServicioExternoException($"Libélula no informó los pagos: {resp.Mensaje ?? "sin detalle"}.");

        var deEsteIdentificador = (resp.Datos ?? []).Where(d => d.Identificador == identificador).ToList();
        var pago = deEsteIdentificador.FirstOrDefault(d => idTransaccion is null || d.IdTransaccion == idTransaccion);
        if (pago is null)
        {
            if (deEsteIdentificador.Count > 0)
                logger.LogWarning("Libélula informa un pago de {Identificador} con otra transacción ({Otra}, se esperaba {IdTransaccion}): no se acredita.",
                    identificador, deEsteIdentificador[0].IdTransaccion, idTransaccion);
            return new EstadoCobro(EstadoTransaccion.Pendiente, null, null, null); // CONSULTAR PAGOS solo lista pagos efectivos
        }

        var fecha = DateTime.TryParseExact(pago.FechaPago, FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f : (DateTime?)null;
        return new EstadoCobro(EstadoTransaccion.Pagada, pago.MontoPagado, fecha, pago.FormaPago);
    }

    /// <summary>Agrega ?nombre=valor (o &amp;nombre=valor) a una URL.</summary>
    public static string ConParametro(string url, string nombre, string valor) =>
        $"{url}{(url.Contains('?') ? '&' : '?')}{nombre}={Uri.EscapeDataString(valor)}";

    private async Task<T> Enviar<T>(string ruta, object cuerpo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opciones.Value.AppKey))
            throw new ServicioExternoException($"Pasarela Libélula sin credenciales (variable de entorno {LibelulaOptions.VariableAppKey}).");
        HttpResponseMessage r;
        try
        {
            r = await http.PostAsJsonAsync(ruta, cuerpo, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "No se pudo conectar con Libélula en {Ruta}", ruta);
            throw new ServicioExternoException("Libélula no está disponible en este momento.");
        }
        using (r)
        {
            if (!r.IsSuccessStatusCode)
            {
                logger.LogWarning("Libélula respondió {Status} en {Ruta}", (int)r.StatusCode, ruta);
                throw new ServicioExternoException($"Libélula respondió {(int)r.StatusCode}.");
            }
            try
            {
                return (await r.Content.ReadFromJsonAsync<T>(Json, ct))!;
            }
            catch (JsonException)
            {
                logger.LogWarning("Libélula respondió algo que no es el JSON esperado en {Ruta}", ruta);
                throw new ServicioExternoException("Libélula respondió en un formato inesperado.");
            }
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

    public class ConsultarPagosRequest
    {
        [JsonPropertyName("appkey")] public string AppKey { get; set; } = "";
        [JsonPropertyName("fecha_inicial")] public string FechaInicial { get; set; } = "";
        [JsonPropertyName("fecha_final")] public string FechaFinal { get; set; } = "";
    }

    public class ConsultarPagosResponse
    {
        [JsonPropertyName("error")] public bool Error { get; set; }
        [JsonPropertyName("mensaje")] public string? Mensaje { get; set; }
        [JsonPropertyName("datos")] public List<PagoRecibido>? Datos { get; set; }
    }

    /// <summary>Un pago recibido (elemento de "datos" en CONSULTAR PAGOS).</summary>
    public class PagoRecibido
    {
        [JsonPropertyName("identificador")] public string? Identificador { get; set; }
        [JsonPropertyName("id_transaccion")] public string? IdTransaccion { get; set; }
        [JsonPropertyName("monto_pagado")] public decimal? MontoPagado { get; set; }
        [JsonPropertyName("fecha_pago")] public string? FechaPago { get; set; }
        [JsonPropertyName("forma_pago")] public string? FormaPago { get; set; }
        [JsonPropertyName("codigo_recaudacion")] public string? CodigoRecaudacion { get; set; }
    }
}
