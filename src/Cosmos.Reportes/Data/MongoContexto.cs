using Cosmos.Reportes.Models;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Conventions;
using MongoDB.Bson.Serialization.Serializers;
using MongoDB.Driver;

namespace Cosmos.Reportes.Data;

public class MongoOptions
{
    public const string Seccion = "Mongo";
    public string BaseDatos { get; set; } = "cosmos_reportes";
}

/// <summary>Acceso a la base de MongoDB del modelo de lectura: colecciones e índices.</summary>
public class MongoContexto
{
    static MongoContexto()
    {
        // Nombres en camelCase, decimales exactos (Decimal128) y fechas devueltas en hora LOCAL: el sistema
        // trabaja en hora de Bolivia (TZ del contenedor) y los reportes agrupan por día local.
        ConventionRegistry.Register("cosmos", new ConventionPack
        {
            new CamelCaseElementNameConvention(),
            new IgnoreExtraElementsConvention(true)
        }, _ => true);
        BsonSerializer.TryRegisterSerializer(new DecimalSerializer(BsonType.Decimal128));
        BsonSerializer.TryRegisterSerializer(new DateTimeSerializer(DateTimeKind.Local));
    }

    public MongoContexto(IMongoClient cliente, string baseDatos)
    {
        Base = cliente.GetDatabase(baseDatos);
        Viajes = Base.GetCollection<ViajeLectura>("viajes");
        Boletos = Base.GetCollection<BoletoLectura>("boletos");
        Pagos = Base.GetCollection<PagoLectura>("pagos");
        Eventos = Base.GetCollection<EventoProcesado>("eventos_procesados");
    }

    public IMongoDatabase Base { get; }
    public IMongoCollection<ViajeLectura> Viajes { get; }
    public IMongoCollection<BoletoLectura> Boletos { get; }
    public IMongoCollection<PagoLectura> Pagos { get; }
    public IMongoCollection<EventoProcesado> Eventos { get; }

    /// <summary>Índices para las consultas por rango de fechas de los reportes (idempotente).</summary>
    public async Task CrearIndicesAsync(CancellationToken ct = default)
    {
        await Boletos.Indexes.CreateManyAsync(
        [
            new CreateIndexModel<BoletoLectura>(Builders<BoletoLectura>.IndexKeys.Ascending(b => b.FechaVenta)),
            new CreateIndexModel<BoletoLectura>(Builders<BoletoLectura>.IndexKeys.Ascending(b => b.FechaAnulacion)),
            new CreateIndexModel<BoletoLectura>(Builders<BoletoLectura>.IndexKeys.Ascending(b => b.FechaReprogramacion)),
            new CreateIndexModel<BoletoLectura>(Builders<BoletoLectura>.IndexKeys.Ascending(b => b.IdViaje))
        ], ct);
        await Viajes.Indexes.CreateOneAsync(new CreateIndexModel<ViajeLectura>(Builders<ViajeLectura>.IndexKeys.Ascending(v => v.FechaHoraSalida)), cancellationToken: ct);
        await Pagos.Indexes.CreateOneAsync(new CreateIndexModel<PagoLectura>(Builders<PagoLectura>.IndexKeys.Ascending(p => p.FechaAcreditacion)), cancellationToken: ct);
    }
}
