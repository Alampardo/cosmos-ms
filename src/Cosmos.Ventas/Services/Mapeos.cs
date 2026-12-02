using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;
using QRCoder;

namespace Cosmos.Ventas.Services;

public static class Mapeos
{
    public static ViajeDto ToDto(this ViajeConConteo c, decimal? precio = null)
    {
        var v = c.Viaje;
        return new ViajeDto(
            v.IdViaje, v.IdHorario, v.IdRuta, v.IdCiudadOrigen, v.Origen, v.IdCiudadDestino, v.Destino,
            v.FechaSalida, v.FechaHoraSalida, v.FechaHoraLlegada, v.IdBus, v.BusNumeroInterno, v.BusPlaca,
            v.IdTipoServicio, v.TipoServicio, v.Estado, c.TotalAsientos, c.AsientosLibres, precio);
    }

    /// <summary>Datos del viaje que viajan en los eventos (Cosmos.Mensajeria.ViajeInfo).</summary>
    public static Cosmos.Mensajeria.ViajeInfo Info(this Viaje v) =>
        new(v.IdViaje, v.IdRuta, v.Origen, v.Destino, v.FechaHoraSalida, v.TipoServicio, v.BusNumeroInterno);

    public static PersonaResumenDto Resumen(this Cliente c) => new(c.Documento, c.Nombres, c.Apellidos);
    public static PersonaResumenDto Resumen(this Pasajero p) => new(p.Documento, p.Nombres, p.Apellidos);

    public static ReservaDto ToDto(this Reserva r, int? idVenta) => new(
        r.IdReserva, r.IdViaje, r.Viaje.Origen, r.Viaje.Destino, r.Viaje.FechaHoraSalida,
        new ClienteResumenDto(r.Cliente.Documento, r.Cliente.Nombres, r.Cliente.Apellidos, r.Cliente.Email, r.Cliente.Telefono),
        r.Estado, r.FechaCreacion, r.ExpiraEn, r.Total, idVenta,
        r.Detalle.OrderBy(d => d.NumeroAsiento)
                 .Select(d => new ReservaAsientoDto(d.NumeroAsiento, d.Pasajero.Resumen(), d.Precio)).ToList(),
        r.Estado == EstadoReserva.PENDIENTE ? (int)Math.Max(0, Math.Floor((r.ExpiraEn - DateTime.Now).TotalSeconds)) : 0);

    public static ViajeResumenDto Resumen(this Viaje v) => new(
        v.IdViaje, v.Origen, v.Destino, v.FechaHoraSalida, v.FechaHoraLlegada, v.TipoServicio, v.BusNumeroInterno, v.BusPlaca);

    public static VentaDto ToDto(this Venta v) => new(
        v.IdVenta, v.IdReserva, v.Fecha, v.Cliente.Resumen(), v.UsernameVendedor, v.OrigenConfirmacion,
        v.IdPago, v.Estado, v.Total,
        v.Viaje.Resumen(),
        // Primero los boletos originales y, a continuación de cada uno, el que lo reemplazó si se reprogramó.
        v.Boletos.OrderBy(b => b.IdBoletoOrigen ?? b.IdBoleto).ThenBy(b => b.IdBoleto)
                 .Select(b => new BoletoDto(b.IdBoleto, b.Codigo, b.NumeroAsiento, b.ViajeAsiento.Piso,
                                            b.ViajeAsiento.Ubicacion, b.Pasajero.Resumen(), b.Precio, b.Estado,
                                            b.FechaAnulacion, b.MotivoAnulacion, QrBoleto(b),
                                            (b.ViajeAsiento.Viaje ?? v.Viaje).Resumen(),
                                            b.FechaReprogramacion, b.MotivoReprogramacion, b.IdBoletoOrigen))
                 .ToList());

    /// <summary>
    /// QR del boleto para el control de abordaje: lleva el código de verificación, el viaje y el asiento.
    /// El código (CSM-XXXXXXXXXX, aleatorio y único) es lo que se valida contra la base.
    /// </summary>
    public static string QrBoleto(Boleto b)
    {
        using var gen = new QRCodeGenerator();
        using var datos = gen.CreateQrCode($"COSMOS|{b.Codigo}|V{b.IdViaje}|A{b.NumeroAsiento}", QRCodeGenerator.ECCLevel.M);
        return "data:image/png;base64," + Convert.ToBase64String(new PngByteQRCode(datos).GetGraphic(5));
    }
}
