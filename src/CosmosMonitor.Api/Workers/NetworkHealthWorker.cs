using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Infrastructure;
using CosmosMonitor.Infrastructure.Network;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Api.Workers;

/// <summary>
/// Cada 30 s revisa DNS e internet; cada hora, certificados y publicación en internet de los sitios.
/// Un error aquí nunca detiene el monitor principal.
/// </summary>
public sealed class NetworkHealthWorker(
    NetworkHealthService health,
    IServiceScopeFactory scopes,
    IOptions<CosmosMonitorOptions> options,
    TimeProvider clock,
    ILogger<NetworkHealthWorker> logger) : BackgroundService
{
    private DateTimeOffset _lastSitesCheck = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var opts = options.Value.Network;
        if (!opts.Enabled)
        {
            logger.LogInformation("Vigilancia de red desactivada (CosmosMonitor:Network:Enabled = false).");
            return;
        }

        // Se deja arrancar primero al monitor principal.
        await Task.Delay(TimeSpan.FromSeconds(5), clock, stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, opts.CheckIntervalSeconds)), clock);

        do
        {
            try
            {
                await health.CheckFastAsync(stoppingToken);

                if (clock.GetUtcNow() - _lastSitesCheck >= TimeSpan.FromMinutes(Math.Max(5, opts.SlowCheckMinutes)))
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var resources = await scope.ServiceProvider.GetRequiredService<IResourceRepository>().GetAllAsync(stoppingToken);
                    await health.CheckSitesAsync(resources, stoppingToken);
                    _lastSitesCheck = clock.GetUtcNow();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error en la vigilancia de red; se reintentará.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
