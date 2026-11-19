using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cosmos.Mensajeria;

public static class Registro
{
    /// <summary>
    /// Outbox + publicador + (opcional) consumidor de <paramref name="cola"/>.
    /// Con RabbitMq:Habilitado = false solo se registra el outbox (los eventos quedan en la tabla).
    /// </summary>
    public static IServiceCollection AddMensajeria<TContext>(
        this IServiceCollection services, IConfiguration config, string servicio, string? cola) where TContext : DbContext
    {
        var seccion = config.GetSection(RabbitMqOptions.Seccion);
        services.Configure<RabbitMqOptions>(seccion);
        services.PostConfigure<RabbitMqOptions>(o => o.Servicio = servicio);
        services.AddSingleton<SenalOutbox>();
        services.AddScoped<IOutbox, Outbox<TContext>>();
        services.AddSingleton<ConexionRabbitMq>();

        if (seccion.GetValue(nameof(RabbitMqOptions.Habilitado), true))
        {
            services.AddHostedService<PublicadorOutbox<TContext>>();
            if (cola is not null)
                services.AddHostedService(sp => new ConsumidorEventos(cola,
                    sp.GetRequiredService<IServiceScopeFactory>(),
                    sp.GetRequiredService<ConexionRabbitMq>(),
                    sp.GetRequiredService<IOptions<RabbitMqOptions>>(),
                    sp.GetRequiredService<ILogger<ConsumidorEventos>>()));
        }
        return services;
    }
}
