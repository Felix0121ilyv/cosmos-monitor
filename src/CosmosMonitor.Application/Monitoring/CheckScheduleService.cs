using CosmosMonitor.Domain.Monitoring;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Application.Monitoring;

/// <summary>Dónde se guardan los intervalos elegidos en Ajustes (un archivo local; no se crean tablas).</summary>
public interface ICheckScheduleStore
{
    /// <summary>Lo guardado, o null si todavía no se eligió nada.</summary>
    CheckSchedule? Load();

    Task SaveAsync(CheckSchedule schedule, CancellationToken cancellationToken);
}

/// <summary>
/// Intervalos de revisión vigentes. Se cambian desde Ajustes y se aplican sin reiniciar Cosmos.
/// Si no hay nada guardado, todas las prioridades usan el intervalo del archivo de configuración.
/// </summary>
public sealed class CheckScheduleService
{
    private readonly ICheckScheduleStore _store;
    private volatile CheckSchedule _current;

    public CheckScheduleService(ICheckScheduleStore store, MonitorPolicy policy, ILogger<CheckScheduleService> logger)
    {
        _store = store;
        CheckSchedule? saved = null;
        try
        {
            saved = store.Load();
        }
        catch (Exception ex)
        {
            // Un archivo dañado o con valores fuera de rango no debe impedir que el monitor arranque.
            logger.LogWarning(ex, "No se pudieron leer los intervalos guardados; se usan los del archivo de configuración.");
        }
        _current = saved ?? CheckSchedule.Uniform(policy.CheckInterval);
    }

    public CheckSchedule Current => _current;

    public async Task UpdateAsync(CheckSchedule schedule, CancellationToken cancellationToken)
    {
        await _store.SaveAsync(schedule, cancellationToken);
        _current = schedule;
    }
}
