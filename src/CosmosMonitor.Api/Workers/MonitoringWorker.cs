using System.Collections.Concurrent;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Monitoring;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Resources;
using CosmosMonitor.Infrastructure;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Api.Workers;

/// <summary>
/// Planificador en segundo plano. Cada segundo mira qué recursos "tocan" y los verifica,
/// con un máximo de verificaciones simultáneas para no cargar la red ni los servidores.
/// Cada recurso lleva su propio reloj: 30 s en normal, 5 s mientras confirma una caída o recuperación.
/// </summary>
public sealed class MonitoringWorker(
    IServiceScopeFactory scopes,
    INetworkSelfCheck network,
    IOptions<CosmosMonitorOptions> options,
    MonitorPolicy policy,
    TimeProvider clock,
    ILogger<MonitoringWorker> logger) : BackgroundService, IMonitorScheduler
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PurgeEvery = TimeSpan.FromHours(1);
    private static readonly TimeSpan MaxStartupSpread = TimeSpan.FromSeconds(10);

    private readonly SemaphoreSlim _slots = new(Math.Clamp(options.Value.MaxConcurrentChecks, 1, 16));
    private readonly ConcurrentDictionary<int, DateTimeOffset> _nextDue = new();
    private readonly ConcurrentDictionary<int, byte> _running = new();
    private Dictionary<int, Resource> _resources = [];

    private volatile bool _reloadRequested = true;
    private volatile bool _runNowRequested;
    private DateTimeOffset _lastPurge = DateTimeOffset.MinValue;
    private DateTimeOffset _lastErrorLog = DateTimeOffset.MinValue;

    /// <summary>Último estado conocido de la red de este equipo (para mostrarlo en el frontend).</summary>
    public bool? LastNetworkAvailable { get; private set; }

    public DateTimeOffset? LastCheckStartedAt { get; private set; }

    /// <summary>Latido del ciclo (avanza cada segundo). Si deja de avanzar, el monitor está detenido.</summary>
    public DateTimeOffset? LastTickAt { get; private set; }

    /// <summary>El último ciclo terminó con error (ej. SQL Server detenido).</summary>
    public bool LastTickFailed { get; private set; }

    public int ActiveResourceCount => _resources.Count;

    public void RequestRunNow() => _runNowRequested = true;

    public void NotifyResourcesChanged() => _reloadRequested = true;

    /// <summary>
    /// Se cambiaron los intervalos en Ajustes: si un recurso tenía su próxima revisión más lejos
    /// que el nuevo intervalo, se adelanta (así un cambio de 5 min a 1 min se nota de inmediato).
    /// </summary>
    public void ApplySchedule(CheckSchedule schedule)
    {
        var now = clock.GetUtcNow();
        foreach (var resource in _resources.Values)
        {
            var limit = now + schedule.For(resource.Alerting.Priority);
            if (_nextDue.TryGetValue(resource.Id, out var due) && due > limit)
                _nextDue[resource.Id] = limit;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick, clock);
        logger.LogInformation("Monitor iniciado: cada {Interval} s, reintentos cada {Retry} s, caída tras {Failures} fallos seguidos, máx. {Slots} verificaciones a la vez.",
            policy.CheckInterval.TotalSeconds, policy.RetryInterval.TotalSeconds, policy.FailuresToConfirmDown, _slots.CurrentCount);

        do
        {
            try
            {
                await TickAsync(stoppingToken);
                LastTickFailed = false;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Ej.: SQL Server detenido. Se reintenta en el próximo tick; el log se limita a uno por minuto.
                var now = clock.GetUtcNow();
                if (now - _lastErrorLog > TimeSpan.FromMinutes(1))
                {
                    logger.LogError(ex, "Error en el ciclo del monitor; se reintentará.");
                    _lastErrorLog = now;
                }
                _reloadRequested = true;
                LastTickFailed = true;
            }

            LastTickAt = clock.GetUtcNow();
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        if (_reloadRequested)
            await ReloadResourcesAsync(cancellationToken);

        var now = clock.GetUtcNow();

        if (_runNowRequested)
        {
            _runNowRequested = false;
            foreach (var id in _resources.Keys)
                _nextDue[id] = now;
        }

        var due = _resources.Values
            .Where(r => _nextDue.TryGetValue(r.Id, out var at) && at <= now && !_running.ContainsKey(r.Id))
            .ToList();

        if (due.Count > 0)
        {
            var networkOk = await network.IsNetworkAvailableAsync(cancellationToken);
            LastNetworkAvailable = networkOk;
            LastCheckStartedAt = now;

            foreach (var resource in due)
            {
                if (_running.TryAdd(resource.Id, 0))
                    _ = CheckOneAsync(resource, networkOk, cancellationToken);
            }
        }

        if (now - _lastPurge > PurgeEvery)
        {
            _lastPurge = now;
            await PurgeAsync(now, cancellationToken);
        }
    }

    private async Task CheckOneAsync(Resource resource, bool networkOk, CancellationToken cancellationToken)
    {
        var delay = policy.CheckInterval;
        try
        {
            await _slots.WaitAsync(cancellationToken);
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var checker = scope.ServiceProvider.GetRequiredService<ResourceChecker>();
                delay = await checker.CheckAsync(resource, networkOk, cancellationToken);
            }
            finally
            {
                _slots.Release();
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "No se pudo verificar {Resource}", resource.Name);
        }
        finally
        {
            // Si el recurso se editó MIENTRAS se verificaba, el resultado es de la definición vieja:
            // se vuelve a verificar ya en lugar de esperar el intervalo completo.
            var editedMeanwhile = _resources.TryGetValue(resource.Id, out var current) && DefinitionChanged(resource, current);
            _nextDue[resource.Id] = editedMeanwhile ? clock.GetUtcNow() : clock.GetUtcNow() + delay;
            _running.TryRemove(resource.Id, out _);
        }
    }

    private async Task ReloadResourcesAsync(CancellationToken cancellationToken)
    {
        _reloadRequested = false;

        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IResourceRepository>();
        var active = (await repository.GetAllAsync(cancellationToken)).Where(r => r.IsActive).ToList();

        var now = clock.GetUtcNow();
        var newOnes = active.Where(r => !_nextDue.ContainsKey(r.Id)).ToList();

        // Los recursos nuevos se reparten en los primeros segundos para no disparar todo a la vez.
        for (var i = 0; i < newOnes.Count; i++)
        {
            var offset = TimeSpan.FromMilliseconds(MaxStartupSpread.TotalMilliseconds * i / Math.Max(1, newOnes.Count));
            _nextDue[newOnes[i].Id] = now + offset;
        }

        // Si se editó el host o las pruebas de un recurso, se verifica ya, sin esperar su intervalo.
        foreach (var resource in active)
        {
            if (_resources.TryGetValue(resource.Id, out var previous) && DefinitionChanged(previous, resource))
            {
                _nextDue[resource.Id] = now;
            }
        }

        var activeIds = active.Select(r => r.Id).ToHashSet();
        foreach (var id in _nextDue.Keys.Where(id => !activeIds.Contains(id)).ToList())
            _nextDue.TryRemove(id, out _);

        _resources = active.ToDictionary(r => r.Id);
        logger.LogInformation("Inventario cargado: {Count} recursos activos.", active.Count);
    }

    /// <summary>Cambió lo que se sondea (host o pruebas). Nombre o grupo no cuentan.</summary>
    private static bool DefinitionChanged(Resource a, Resource b) =>
        a.Host != b.Host || !a.Probes.SequenceEqual(b.Probes);

    private async Task PurgeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var opts = options.Value;
        await using var scope = scopes.CreateAsyncScope();
        var history = scope.ServiceProvider.GetRequiredService<ICheckHistoryRepository>();
        await history.PurgeAsync(
            now.AddDays(-Math.Max(1, opts.RawRetentionDays)),
            now.AddDays(-Math.Max(7, opts.HourlyRetentionDays)),
            cancellationToken);
    }
}
