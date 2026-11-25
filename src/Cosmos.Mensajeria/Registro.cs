using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cosmos.Mensajeria;

public static class Registro
{
    /// <summary>
    /// Outbox + publicador + (opcional) consumidor de <paramref name="cola"/>. Para servicios que
    /// publican eventos con base relacional (Ventas, Pagos).
    /// Con RabbitMq:Habilitado = false solo se registra el outbox (los eventos quedan en la tabla).
    /// </summary>
    public static IServiceCollection AddMensajeria<TContext>(
        this IServiceCollection services, IConfiguration config, string servicio, string? cola) where TContext : DbContext
    {
        var habilitado = RegistrarConexion(services, config, servicio);
        services.AddSingleton<SenalOutbox>();
        services.AddScoped<IOutbox, Outbox<TContext>>();

        if (habilitado)
        {
            services.AddHostedService<PublicadorOutbox<TContext>>();
            if (cola is not null) RegistrarConsumidor(services, cola);
        }
        return services;
    }

    /// <summary>
    /// Solo consumidor de <paramref name="cola"/>, sin outbox: para servicios que no publican eventos
    /// (Cosmos.Reportes, modelo de lectura). Con RabbitMq:Habilitado = false no se conecta.
    /// </summary>
    public static IServiceCollection AddConsumidorEventos(
        this IServiceCollection services, IConfiguration config, string servicio, string cola)
    {
        if (RegistrarConexion(services, config, servicio)) RegistrarConsumidor(services, cola);
        return services;
    }

    private static bool RegistrarConexion(IServiceCollection services, IConfiguration config, string servicio)
    {
        var seccion = config.GetSection(RabbitMqOptions.Seccion);
        services.Configure<RabbitMqOptions>(seccion);
        services.PostConfigure<RabbitMqOptions>(o => o.Servicio = servicio);
        services.AddSingleton<ConexionRabbitMq>();
        return seccion.GetValue(nameof(RabbitMqOptions.Habilitado), true);
    }

    private static void RegistrarConsumidor(IServiceCollection services, string cola) =>
        services.AddHostedService(sp => new ConsumidorEventos(cola,
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<ConexionRabbitMq>(),
            sp.GetRequiredService<IOptions<RabbitMqOptions>>(),
            sp.GetRequiredService<ILogger<ConsumidorEventos>>()));
}
