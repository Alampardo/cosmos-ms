using MongoDB.Bson.Serialization.Attributes;

namespace Cosmos.Reportes.Models;

/*
 * Modelo de LECTURA (CQRS). Estas colecciones no son la fuente de verdad: se construyen solo con los
 * eventos que publican Ventas y Pagos, desnormalizadas para que cada reporte sea una consulta simple
 * (sin joins entre servicios). El _id de cada documento es el id de origen (viaje, boleto, pago): así
 * aplicar dos veces el mismo hecho actualiza el mismo documento en lugar de duplicarlo.
 */

/// <summary>Viaje programado (evento viaje.programado). Capacidad null si solo se conoce por una venta.</summary>
public class ViajeLectura
{
    [BsonId] public int IdViaje { get; set; }
    public int IdRuta { get; set; }
    public string Ruta { get; set; } = null!;
    public string Origen { get; set; } = null!;
    public string Destino { get; set; } = null!;
    public DateTime FechaHoraSalida { get; set; }
    public string TipoServicio { get; set; } = null!;
    public string Bus { get; set; } = null!;
    public int? Capacidad { get; set; }
    public DateTime? FechaProgramacion { get; set; }
}

public static class EstadosBoleto
{
    public const string Vigente = "VIGENTE";
    public const string Anulado = "ANULADO";
    /// <summary>Se trasladó a otro viaje: lo reemplaza el boleto cuyo IdBoletoOrigen es este. No cuenta como venta.</summary>
    public const string Reprogramado = "REPROGRAMADO";
}

/// <summary>Un boleto emitido, con todo lo que piden los reportes (venta, viaje, canal, sucursal, vendedor).</summary>
public class BoletoLectura
{
    [BsonId] public int IdBoleto { get; set; }
    public string Codigo { get; set; } = null!;
    public int IdVenta { get; set; }
    public int IdReserva { get; set; }
    public DateTime FechaVenta { get; set; }
    /// <summary>VENTANILLA (efectivo) o EN_LINEA (QR).</summary>
    public string Canal { get; set; } = null!;
    public int? IdPago { get; set; }
    /// <summary>Null en las ventas sin sucursal (en línea).</summary>
    public string? Sucursal { get; set; }
    public int IdUsuarioVendedor { get; set; }
    public string Vendedor { get; set; } = null!;
    public string ClienteDocumento { get; set; } = null!;
    public string ClienteNombre { get; set; } = null!;
    public int IdViaje { get; set; }
    public int IdRuta { get; set; }
    public string Ruta { get; set; } = null!;
    public DateTime FechaHoraSalida { get; set; }
    public string TipoServicio { get; set; } = null!;
    public short NumeroAsiento { get; set; }
    public decimal Precio { get; set; }
    public string Estado { get; set; } = EstadosBoleto.Vigente;
    public DateTime? FechaAnulacion { get; set; }
    public string? MotivoAnulacion { get; set; }
    /// <summary>Usuario que anuló o reprogramó el boleto.</summary>
    public string? Responsable { get; set; }
    public DateTime? FechaReprogramacion { get; set; }
    public string? MotivoReprogramacion { get; set; }
    /// <summary>En un boleto reprogramado: el boleto nuevo (código, ruta, salida y asiento).</summary>
    public string? ReprogramadoA { get; set; }
    /// <summary>En el boleto nuevo de una reprogramación: el boleto que reemplaza.</summary>
    public int? IdBoletoOrigen { get; set; }
}

/// <summary>Pago acreditado por la pasarela (evento pago.confirmado).</summary>
public class PagoLectura
{
    [BsonId] public int IdPago { get; set; }
    public int IdReserva { get; set; }
    public decimal Monto { get; set; }
    public string Moneda { get; set; } = "BOB";
    public DateTime FechaAcreditacion { get; set; }
    public string Pasarela { get; set; } = null!;
}

/// <summary>Registro de idempotencia: un evento (por su IdEvento) se aplica una sola vez.</summary>
public class EventoProcesado
{
    [BsonId] public string IdEvento { get; set; } = null!;
    public string Tipo { get; set; } = null!;
    public DateTime FechaEvento { get; set; }
    public DateTime Procesado { get; set; }
}
