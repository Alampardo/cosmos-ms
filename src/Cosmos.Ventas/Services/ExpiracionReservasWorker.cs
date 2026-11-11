using Cosmos.Ventas.Services.Interfaces;
using Microsoft.Extensions.Options;

namespace Cosmos.Ventas.Services;

/// <summary>
/// Proceso en segundo plano: cada N segundos marca como EXPIRADAS las reservas vencidas
/// y devuelve sus asientos a LIBRE. Si estuviera detenido, la consulta del plano del
/// viaje y la creación de reservas también tratan como libres los asientos vencidos.
/// </summary>
public class ExpiracionReservasWorker(
    IServiceScopeFactory scopes,
    IOptions<ReservasOptions> opciones,
    ILogger<ExpiracionReservasWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalo = TimeSpan.FromSeconds(Math.Max(5, opciones.Value.IntervaloLimpiezaSegundos));
        logger.LogInformation("Expiración de reservas cada {Segundos} s (vencen a los {Min} min).",
            intervalo.TotalSeconds, opciones.Value.MinutosExpiracion);

        using var timer = new PeriodicTimer(intervalo);
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IReservaService>().LiberarVencidasAsync();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                // Un fallo puntual (BD caída, interbloqueo) no detiene el proceso: se reintenta en el próximo ciclo.
                logger.LogWarning(ex, "No se pudieron liberar las reservas vencidas en este ciclo.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
