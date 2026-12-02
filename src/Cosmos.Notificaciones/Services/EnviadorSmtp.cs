using Cosmos.Notificaciones.Services.Interfaces;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Cosmos.Notificaciones.Services;

/// <summary>
/// Entrega por SMTP con MailKit. Dentro del dominio correotecnoweb.com el servidor es el destino final
/// (registro MX), así que basta el puerto 25 sin autenticación. Sin TLS: es la red interna de Docker.
/// </summary>
public class EnviadorSmtp(IOptions<CorreoOptions> opciones) : IEnviadorCorreo
{
    public async Task EnviarAsync(CorreoSaliente correo, CancellationToken ct)
    {
        var o = opciones.Value;
        var mensaje = new MimeMessage
        {
            Subject = correo.Asunto,
            MessageId = correo.MessageId,
            Body = new BodyBuilder { HtmlBody = correo.Html, TextBody = correo.Texto }.ToMessageBody()
        };
        mensaje.From.Add(new MailboxAddress(o.NombreRemitente, o.Remitente));
        mensaje.To.Add(new MailboxAddress(correo.NombrePara ?? "", correo.Para));

        using var tiempo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        tiempo.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, o.TimeoutSegundos)));
        using var smtp = new SmtpClient { Timeout = Math.Max(1, o.TimeoutSegundos) * 1000 };
        try
        {
            await smtp.ConnectAsync(o.Servidor, o.Puerto, SecureSocketOptions.None, tiempo.Token);
            await smtp.SendAsync(mensaje, tiempo.Token);
            await smtp.DisconnectAsync(true, tiempo.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Venció nuestro plazo, no se está apagando el servicio: que el historial lo diga claro.
            throw new TimeoutException(
                $"El servidor de correo {o.Servidor}:{o.Puerto} no respondió en {Math.Max(1, o.TimeoutSegundos)} s.");
        }
    }
}
