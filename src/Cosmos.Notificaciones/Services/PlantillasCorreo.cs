using System.Globalization;
using System.Net;
using System.Text;
using Cosmos.Mensajeria;

namespace Cosmos.Notificaciones.Services;

/// <summary>Asunto y cuerpo (HTML y texto plano) de un correo.</summary>
public record CorreoArmado(string Asunto, string Html, string Texto);

/// <summary>
/// Correos al comprador. HTML con tablas y estilos en línea (lo que respetan los clientes de correo),
/// más una versión en texto plano con lo mismo. Fechas y montos en español, sin depender de la cultura
/// instalada en el contenedor.
/// </summary>
public static class PlantillasCorreo
{
    private const string Primario = "#3d3fbf";
    private const string Acento = "#f2a541";

    // ------------------------------------------------------------------ eventos

    public static CorreoArmado BoletosEmitidos(BoletosEmitidosEvento e, string urlFrontend)
    {
        var v = e.Viaje;
        var n = e.Boletos.Count;
        var asunto = $"{(n == 1 ? "Su boleto" : $"Sus {n} boletos")}: {v.Origen} → {v.Destino}, {FechaCorta(v.FechaHoraSalida)}";
        var canal = e.Canal == Canales.EnLinea
            ? "Compra en línea, pagada con QR."
            : $"Compra en ventanilla{(string.IsNullOrWhiteSpace(e.Sucursal) ? "" : $" ({e.Sucursal})")}, pagada en efectivo.";

        var filas = new StringBuilder();
        foreach (var b in e.Boletos)
            filas.Append(Fila(
                $"<span style=\"display:inline-block;min-width:28px;padding:4px 8px;border-radius:8px;background:#eef0ff;color:{Primario};font-weight:700;text-align:center\">{b.NumeroAsiento}</span>",
                $"<span style=\"font-family:Consolas,Menlo,monospace;font-size:15px;letter-spacing:.5px;color:#1b1d3a\">{H(b.Codigo)}</span>",
                $"Bs {Monto(b.Precio)}"));

        var html = Marco(
            titulo: n == 1 ? "Su boleto está listo" : "Sus boletos están listos",
            saludo: e.ClienteNombre,
            cuerpo: $"""
                <p style="margin:0 0 18px">Gracias por viajar con Flota Cosmos. Presente el <strong>código del boleto</strong> al abordar.</p>
                {TarjetaViaje(v)}
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;margin:22px 0 6px">
                  <tr style="color:#6b6f93;font-size:12px;text-transform:uppercase;letter-spacing:.6px">
                    <td style="padding:0 0 8px">Asiento</td><td style="padding:0 0 8px">Código</td><td style="padding:0 0 8px;text-align:right">Precio</td>
                  </tr>
                  {filas}
                  <tr>
                    <td colspan="2" style="padding:14px 0 0;font-weight:700;color:#1b1d3a">Total</td>
                    <td style="padding:14px 0 0;text-align:right;font-weight:700;font-size:18px;color:{Primario}">Bs {Monto(e.Total)}</td>
                  </tr>
                </table>
                <p style="margin:18px 0 0;color:#6b6f93;font-size:13px">{H(canal)} Venta N.º {e.IdVenta}.</p>
                {Boton("Ver mis boletos", $"{urlFrontend.TrimEnd('/')}/consultas/mis-boletos")}
                """);

        var texto = new StringBuilder()
            .AppendLine($"Hola {e.ClienteNombre},").AppendLine()
            .AppendLine(n == 1 ? "Su boleto está listo." : "Sus boletos están listos.").AppendLine()
            .AppendLine(ViajeTexto(v)).AppendLine();
        foreach (var b in e.Boletos) texto.AppendLine($"  Asiento {b.NumeroAsiento,-3}  {b.Codigo}  Bs {Monto(b.Precio)}");
        texto.AppendLine($"  Total: Bs {Monto(e.Total)}").AppendLine()
            .AppendLine($"{canal} Venta N.º {e.IdVenta}.")
            .AppendLine("Presente el código del boleto al abordar.");
        return new CorreoArmado(asunto, html, Pie(texto));
    }

    public static CorreoArmado BoletosAnulados(BoletosAnuladosEvento e)
    {
        var n = e.Boletos.Count;
        var asunto = $"{(n == 1 ? "Boleto anulado" : $"{n} boletos anulados")} · venta N.º {e.IdVenta}";
        var devolucion = e.IdPago is not null
            ? $"Le devolveremos <strong>Bs {Monto(e.MontoDevolver)}</strong> por el mismo medio con el que pagó (QR)."
            : $"El importe de <strong>Bs {Monto(e.MontoDevolver)}</strong> se devuelve en la ventanilla donde compró.";

        var filas = new StringBuilder();
        foreach (var b in e.Boletos)
            filas.Append(Fila(
                $"Asiento {b.NumeroAsiento}",
                $"<span style=\"font-family:Consolas,Menlo,monospace;text-decoration:line-through;color:#9a9db8\">{H(b.Codigo)}</span>",
                $"Bs {Monto(b.Precio)}"));

        var html = Marco(
            titulo: n == 1 ? "Su boleto fue anulado" : "Sus boletos fueron anulados",
            saludo: e.ClienteNombre,
            cuerpo: $"""
                <p style="margin:0 0 18px">Se {(n == 1 ? "anuló el siguiente boleto" : $"anularon los siguientes {n} boletos")} de su compra (venta N.º {e.IdVenta}). Ya no son válidos para abordar.</p>
                {(e.Viaje is { } v ? TarjetaViaje(v) : "")}
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;margin:22px 0 6px">{filas}</table>
                {(string.IsNullOrWhiteSpace(e.Motivo) ? "" : $"<p style=\"margin:18px 0 0\"><span style=\"color:#6b6f93\">Motivo:</span> {H(e.Motivo)}</p>")}
                <div style="margin:20px 0 0;padding:14px 16px;border-radius:12px;background:#fff6e8;border:1px solid #f6d9a8;color:#6a4a12">{devolucion}</div>
                """);

        var texto = new StringBuilder().AppendLine($"Hola {e.ClienteNombre ?? ""},").AppendLine()
            .AppendLine($"Se anularon {n} boleto(s) de la venta N.º {e.IdVenta}. Ya no son válidos para abordar.").AppendLine();
        if (e.Viaje is { } vt) texto.AppendLine(ViajeTexto(vt)).AppendLine();
        foreach (var b in e.Boletos) texto.AppendLine($"  Asiento {b.NumeroAsiento,-3}  {b.Codigo}  Bs {Monto(b.Precio)}");
        if (!string.IsNullOrWhiteSpace(e.Motivo)) texto.AppendLine().AppendLine($"Motivo: {e.Motivo}");
        texto.AppendLine().AppendLine(e.IdPago is not null
            ? $"Le devolveremos Bs {Monto(e.MontoDevolver)} por el mismo medio con el que pagó (QR)."
            : $"El importe de Bs {Monto(e.MontoDevolver)} se devuelve en la ventanilla donde compró.");
        return new CorreoArmado(asunto, html, Pie(texto));
    }

    public static CorreoArmado PagoConfirmado(PagoConfirmadoEvento e)
    {
        var asunto = $"Pago recibido: Bs {Monto(e.Monto)} · reserva N.º {e.IdReserva}";
        var filas = new StringBuilder()
            .Append(Dato("Monto", $"<strong style=\"font-size:18px;color:{Primario}\">Bs {Monto(e.Monto)}</strong>"))
            .Append(Dato("Fecha", H(FechaLarga(e.FechaPago))))
            .Append(Dato("Medio", $"QR · {H(e.Pasarela)}"))
            .Append(Dato("Reserva", $"N.º {e.IdReserva}"))
            .Append(Dato("Pago", $"N.º {e.IdPago}"));
        if (!string.IsNullOrWhiteSpace(e.IdTransaccion))
            filas.Append(Dato("Transacción", $"<span style=\"font-family:Consolas,Menlo,monospace;font-size:13px\">{H(e.IdTransaccion)}</span>"));

        var html = Marco(
            titulo: "Recibimos su pago",
            saludo: e.ClienteNombre,
            cuerpo: $"""
                <p style="margin:0 0 18px">Su pago con QR fue acreditado. En unos momentos le llegará otro correo con sus boletos.</p>
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;background:#f7f8fd;border-radius:14px">{filas}</table>
                <p style="margin:18px 0 0;color:#6b6f93;font-size:13px">Guarde este correo como comprobante del pago.</p>
                """);

        var texto = new StringBuilder().AppendLine($"Hola {e.ClienteNombre ?? ""},").AppendLine()
            .AppendLine("Su pago con QR fue acreditado. En unos momentos le llegará otro correo con sus boletos.").AppendLine()
            .AppendLine($"  Monto:       Bs {Monto(e.Monto)}")
            .AppendLine($"  Fecha:       {FechaLarga(e.FechaPago)}")
            .AppendLine($"  Medio:       QR · {e.Pasarela}")
            .AppendLine($"  Reserva:     N.º {e.IdReserva}")
            .AppendLine($"  Pago:        N.º {e.IdPago}");
        if (!string.IsNullOrWhiteSpace(e.IdTransaccion)) texto.AppendLine($"  Transacción: {e.IdTransaccion}");
        return new CorreoArmado(asunto, html, Pie(texto));
    }

    // ------------------------------------------------------------------ piezas

    private static string Marco(string titulo, string? saludo, string cuerpo) => $"""
        <!DOCTYPE html>
        <html lang="es"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>{H(titulo)}</title></head>
        <body style="margin:0;padding:0;background:#eef0f7">
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#eef0f7;padding:28px 12px;font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif">
          <tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:600px;background:#ffffff;border-radius:18px;overflow:hidden;box-shadow:0 6px 24px rgba(23,26,53,.08)">
              <tr><td style="background:#23266b;background-image:linear-gradient(135deg,#23266b 0%,{Primario} 100%);padding:26px 32px;color:#ffffff">
                <table role="presentation" cellpadding="0" cellspacing="0"><tr>
                  <td style="width:38px;height:38px;border-radius:10px;background:rgba(255,255,255,.14);text-align:center;vertical-align:middle">
                    <span style="display:inline-block;width:14px;height:14px;border-radius:50%;background:{Acento}"></span></td>
                  <td style="padding-left:12px"><div style="font-size:17px;font-weight:700;letter-spacing:.2px">Flota Cosmos</div>
                    <div style="font-size:12px;color:#c9cbf0">Transporte interdepartamental</div></td>
                </tr></table>
                <div style="font-size:24px;font-weight:700;margin-top:22px">{H(titulo)}</div>
              </td></tr>
              <tr><td style="padding:28px 32px 30px;color:#2b2e4a;font-size:15px;line-height:1.55">
                <p style="margin:0 0 14px">Hola{(string.IsNullOrWhiteSpace(saludo) ? "" : $" <strong>{H(saludo.Trim())}</strong>")},</p>
                {cuerpo}
              </td></tr>
              <tr><td style="padding:18px 32px;background:#f7f8fd;color:#8a8dab;font-size:12px;line-height:1.5">
                Este correo lo envió automáticamente Flota Cosmos (notificaciones@correotecnoweb.com). No es necesario responderlo.
              </td></tr>
            </table>
          </td></tr>
        </table>
        </body></html>
        """;

    private static string TarjetaViaje(ViajeInfo v) => $"""
        <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:separate;border:1px solid #e3e5f3;border-radius:14px">
          <tr><td style="padding:16px 18px">
            <div style="font-size:12px;color:#6b6f93;text-transform:uppercase;letter-spacing:.6px">Viaje</div>
            <div style="font-size:19px;font-weight:700;color:#1b1d3a;margin:4px 0 2px">{H(v.Origen)} <span style="color:{Acento}">→</span> {H(v.Destino)}</div>
            <div style="color:#2b2e4a">Sale el <strong>{H(FechaLarga(v.FechaHoraSalida))}</strong></div>
            <div style="color:#6b6f93;font-size:13px;margin-top:4px">Servicio {H(v.TipoServicio)} · Bus {H(v.BusNumeroInterno)}</div>
          </td></tr>
        </table>
        """;

    private static string Fila(string a, string b, string c) => $"""
        <tr>
          <td style="padding:10px 0;border-top:1px solid #eceef8">{a}</td>
          <td style="padding:10px 0;border-top:1px solid #eceef8">{b}</td>
          <td style="padding:10px 0;border-top:1px solid #eceef8;text-align:right;color:#2b2e4a">{c}</td>
        </tr>
        """;

    private static string Dato(string etiqueta, string valor) =>
        $"<tr><td style=\"padding:10px 18px;color:#6b6f93;width:120px\">{etiqueta}</td><td style=\"padding:10px 18px;color:#1b1d3a\">{valor}</td></tr>";

    private static string Boton(string texto, string url) => $"""
        <table role="presentation" cellpadding="0" cellspacing="0" style="margin:22px 0 0"><tr>
          <td style="border-radius:10px;background:{Primario}"><a href="{H(url)}" style="display:inline-block;padding:12px 22px;color:#ffffff;text-decoration:none;font-weight:600">{H(texto)}</a></td>
        </tr></table>
        """;

    private static string ViajeTexto(ViajeInfo v) =>
        $"Viaje: {v.Origen} → {v.Destino}\nSale el {FechaLarga(v.FechaHoraSalida)}\nServicio {v.TipoServicio} · Bus {v.BusNumeroInterno}";

    private static string Pie(StringBuilder texto) => texto.AppendLine().AppendLine("—")
        .AppendLine("Flota Cosmos · Transporte interdepartamental").ToString();

    // ------------------------------------------------------------------ formato

    private static readonly string[] Dias = ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"];
    private static readonly string[] Meses = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio",
                                              "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    /// <summary>"miércoles 3 de diciembre de 2026, 08:00".</summary>
    public static string FechaLarga(DateTime f) => $"{Dias[(int)f.DayOfWeek]} {f.Day} de {Meses[f.Month - 1]} de {f.Year}, {f:HH:mm}";

    /// <summary>"3 dic 08:00".</summary>
    public static string FechaCorta(DateTime f) => $"{f.Day} {Meses[f.Month - 1][..3]} {f:HH:mm}";

    /// <summary>"1.234,50".</summary>
    public static string Monto(decimal m) => m.ToString("#,##0.00", CultureInfo.InvariantCulture)
        .Replace(",", "\u0001").Replace(".", ",").Replace("\u0001", ".");

    private static string H(string? s) => WebUtility.HtmlEncode(s ?? "");
}
