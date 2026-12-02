using System.Globalization;
using System.Security.Cryptography;
using Cosmos.Pagos.Data;
using Cosmos.Pagos.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using QRCoder;

namespace Cosmos.Pagos.Pasarelas;

/// <summary>
/// Pasarela de demostración (la activa por defecto). Guarda sus transacciones en
/// pasarela_simulada_transaccion, como lo haría una pasarela externa de su lado, y genera un QR real
/// con el monto y la referencia. La pantalla /pasarela-simulada/{id} permite marcar el pago como
/// exitoso o rechazado; al hacerlo avisa al callback igual que Libélula
/// (?transaction_id=...&amp;identificador=...).
/// </summary>
public class PasarelaSimulada(PagosDbContext db, IOptions<PasarelaOptions> opciones) : IPasarelaPago
{
    public const string NombrePasarela = "SIMULADA";
    public string Nombre => NombrePasarela;

    public async Task<CobroGenerado> GenerarCobroAsync(SolicitudCobro s, CancellationToken ct = default)
    {
        var tx = new TransaccionSimulada
        {
            IdTransaccion = "SIM-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(8)),
            Identificador = s.Identificador,
            Descripcion = s.Descripcion.Length > 300 ? s.Descripcion[..300] : s.Descripcion,
            Monto = s.Monto,
            Moneda = s.Moneda,
            CallbackUrl = s.CallbackUrl,
            UrlRetorno = s.UrlRetorno,
            FechaCreacion = DateTime.Now
        };
        db.TransaccionesSimuladas.Add(tx);
        await db.SaveChangesAsync(ct);

        var url = $"{opciones.Value.UrlPublicaSimulada.TrimEnd('/')}/pasarela-simulada/{tx.IdTransaccion}";
        return new CobroGenerado(tx.IdTransaccion, url, GenerarQr(url, s.Identificador, s.Monto, s.Moneda), CodigoRecaudacion: null);
    }

    public async Task<EstadoCobro> VerificarAsync(string identificador, string? idTransaccion, DateTime registrado, CancellationToken ct = default)
    {
        var tx = await db.TransaccionesSimuladas.AsNoTracking().FirstOrDefaultAsync(t => t.Identificador == identificador, ct);
        if (tx is null) return new EstadoCobro(EstadoTransaccion.Pendiente, null, null, "Transacción desconocida para la pasarela.");
        return tx.Estado switch
        {
            EstadoSimulada.Pagada => new EstadoCobro(EstadoTransaccion.Pagada, tx.MontoPagado, tx.FechaResolucion, null),
            EstadoSimulada.Rechazada => new EstadoCobro(EstadoTransaccion.Rechazada, null, tx.FechaResolucion, "Pago rechazado por el banco emisor (simulado)."),
            _ => new EstadoCobro(EstadoTransaccion.Pendiente, null, null, null)
        };
    }

    // ------------------------------------------------ lado "pasarela": lo usa la pantalla simulada

    public Task<TransaccionSimulada?> ObtenerTransaccionAsync(string idTransaccion) =>
        db.TransaccionesSimuladas.AsNoTracking().FirstOrDefaultAsync(t => t.IdTransaccion == idTransaccion);

    /// <summary>
    /// El "cliente" paga o el "banco" rechaza. Solo una vez: una transacción resuelta no cambia.
    /// <paramref name="montoPagado"/> permite simular un pago por un importe distinto.
    /// </summary>
    public async Task<TransaccionSimulada?> ResolverAsync(string idTransaccion, bool pagada, decimal? montoPagado)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var t = (await db.TransaccionesSimuladas
            .FromSqlInterpolated($"SELECT * FROM pasarela_simulada_transaccion WHERE id_transaccion = {idTransaccion} FOR UPDATE")
            .ToListAsync()).FirstOrDefault();
        if (t is null || t.Estado != EstadoSimulada.Pendiente)
            return t;
        t.Estado = pagada ? EstadoSimulada.Pagada : EstadoSimulada.Rechazada;
        t.MontoPagado = pagada ? montoPagado ?? t.Monto : null;
        t.FechaResolucion = DateTime.Now;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return t;
    }

    /// <summary>
    /// QR (PNG en data URI) cuyo contenido lleva la URL de pago, la referencia y el monto:
    /// "https://.../pasarela-simulada/SIM-...?ref=CSM-PAG-...&amp;monto=240.00&amp;moneda=BOB".
    /// </summary>
    public static string GenerarQr(string url, string referencia, decimal monto, string moneda)
    {
        var contenido = $"{url}?ref={Uri.EscapeDataString(referencia)}&monto={monto.ToString("0.00", CultureInfo.InvariantCulture)}&moneda={moneda}";
        using var gen = new QRCodeGenerator();
        using var datos = gen.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(datos).GetGraphic(6);
        return "data:image/png;base64," + Convert.ToBase64String(png);
    }
}
