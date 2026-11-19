using Cosmos.Ventas.DTOs;
using Cosmos.Ventas.Models;
using Cosmos.Ventas.Repositories.Interfaces;

namespace Cosmos.Ventas.Services;

public static class Mapeos
{
    public static ViajeDto ToDto(this ViajeConConteo c)
    {
        var v = c.Viaje;
        return new ViajeDto(
            v.IdViaje, v.IdHorario, v.IdRuta, v.IdCiudadOrigen, v.Origen, v.IdCiudadDestino, v.Destino,
            v.FechaSalida, v.FechaHoraSalida, v.FechaHoraLlegada, v.IdBus, v.BusNumeroInterno, v.BusPlaca,
            v.IdTipoServicio, v.TipoServicio, v.Estado, c.TotalAsientos, c.AsientosLibres);
    }

    public static PersonaResumenDto Resumen(this Cliente c) => new(c.Documento, c.Nombres, c.Apellidos);
    public static PersonaResumenDto Resumen(this Pasajero p) => new(p.Documento, p.Nombres, p.Apellidos);

    public static ReservaDto ToDto(this Reserva r, int? idVenta) => new(
        r.IdReserva, r.IdViaje, r.Viaje.Origen, r.Viaje.Destino, r.Viaje.FechaHoraSalida,
        new ClienteResumenDto(r.Cliente.Documento, r.Cliente.Nombres, r.Cliente.Apellidos, r.Cliente.Email, r.Cliente.Telefono),
        r.Estado, r.FechaCreacion, r.ExpiraEn, r.Total, idVenta,
        r.Detalle.OrderBy(d => d.NumeroAsiento)
                 .Select(d => new ReservaAsientoDto(d.NumeroAsiento, d.Pasajero.Resumen(), d.Precio)).ToList());

    public static VentaDto ToDto(this Venta v) => new(
        v.IdVenta, v.IdReserva, v.Fecha, v.Cliente.Resumen(), v.UsernameVendedor, v.OrigenConfirmacion,
        v.IdPago, v.Estado, v.Total,
        new ViajeResumenDto(v.Viaje.IdViaje, v.Viaje.Origen, v.Viaje.Destino, v.Viaje.FechaHoraSalida,
                            v.Viaje.FechaHoraLlegada, v.Viaje.TipoServicio, v.Viaje.BusNumeroInterno, v.Viaje.BusPlaca),
        v.Boletos.OrderBy(b => b.NumeroAsiento)
                 .Select(b => new BoletoDto(b.IdBoleto, b.Codigo, b.NumeroAsiento, b.ViajeAsiento.Piso,
                                            b.ViajeAsiento.Ubicacion, b.Pasajero.Resumen(), b.Precio, b.Estado))
                 .ToList());
}
