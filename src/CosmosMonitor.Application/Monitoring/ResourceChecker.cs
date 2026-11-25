using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Alerts;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Application.Monitoring;

/// <summary>
/// Caso de uso: verificar UN recurso.
/// Ejecuta sus pruebas, evalúa, aplica la máquina de estados, guarda todo, abre/cierra incidentes,
/// decide si avisar (según la campana y la prioridad) y publica en vivo.
/// Devuelve cuándo debe volver a verificarse.
/// </summary>
public sealed class ResourceChecker(
    IProbeRunner probeRunner,
    IHealthStateRepository states,
    ICheckHistoryRepository history,
    IIncidentRepository incidents,
    IMonitoringReadModel readModel,
    MonitoringQueries queries,
    AlertService alertService,
    IMonitorEvents events,
    MonitorPolicy policy,
    CheckScheduleService schedule,
    ICloudAccessPolicy cloud,
    RecentChecksBoard recentChecks,
    TimeProvider clock,
    ILogger<ResourceChecker> logger)
{
    public async Task<TimeSpan> CheckAsync(Resource resource, bool networkAvailable, CancellationToken cancellationToken)
    {
        // Permiso pendiente: jamás se contacta un destino en la nube sin autorización, aunque el recurso esté activo.
        if (cloud.BlockedHostsOf(resource) is [var blocked, ..])
        {
            logger.LogWarning("{Resource}: no se verifica. {Reason}", resource.Name, CloudTargets.PendingPermissionMessage(blocked));
            return schedule.Current.For(resource.Alerting.Priority);
        }

        // Si la red de este equipo está caída no se sondea nada: no se puede culpar al recurso.
        if (!networkAvailable)
            return policy.RetryInterval;

        var current = await states.GetAsync(resource.Id, cancellationToken) ?? HealthState.Initial(clock.GetUtcNow());

        var results = await RunProbesAsync(resource, cancellationToken);
        var now = clock.GetUtcNow();

        // En servidores, un rechazo de conexión también prueba que el equipo está encendido.
        var evaluation = CheckEvaluator.Evaluate(results, policy.SlowThreshold, hostReachability: resource.Kind == ResourceKind.Server);
        evaluation = GuardAgainstMassFailure(resource, current, evaluation, now);
        var transition = HealthStateMachine.Apply(current, evaluation, now, policy);

        await states.SaveAsync(resource.Id, transition.Current, results.Select(ProbeOutcome.From).ToList(), cancellationToken);

        if (evaluation.Outcome != CheckOutcome.Inconclusive)
            await history.AddAsync(resource.Id, now, evaluation, cancellationToken);

        if (transition.OpensIncident)
            await OpenIncidentAsync(resource, transition, evaluation, now, cancellationToken);
        else if (transition.ClosesIncident)
            await CloseIncidentAsync(resource, transition, evaluation, now, cancellationToken);

        if (transition.StatusChanged)
        {
            logger.LogInformation("{Resource}: {From} → {To} ({Summary})",
                resource.Name, transition.Previous.Status, transition.Current.Status, evaluation.Summary);
        }

        await alertService.EvaluateAsync(resource, transition, cancellationToken);

        var status = await queries.GetResourceStatusAsync(resource.Id, cancellationToken);
        if (status is not null)
            await events.ResourceUpdatedAsync(status, cancellationToken);

        // Confirmando una caída o recuperación: reintento rápido. En normal: el intervalo de su prioridad (Ajustes).
        return transition.Current.IsConfirming ? policy.RetryInterval : schedule.Current.For(resource.Alerting.Priority);
    }

    /// <summary>
    /// Si fallan muchos recursos sanos a la vez, la falla es de este equipo (ej. 23-nov: sin puertos libres
    /// y sin memoria, con la puerta de enlace respondiendo): la verificación queda "sin datos" y no cuenta.
    /// </summary>
    private CheckEvaluation GuardAgainstMassFailure(Resource resource, HealthState current, CheckEvaluation evaluation, DateTimeOffset now)
    {
        if (evaluation.Outcome == CheckOutcome.Inconclusive)
            return evaluation;

        // Solo los sanos alimentan la regla: uno que ya está caído (o sin verificar) no dice nada de este equipo.
        var wasHealthy = current.Status is HealthStatus.Up or HealthStatus.Slow or HealthStatus.Suspect;
        if (wasHealthy)
            recentChecks.Record(resource.Id, now, evaluation.Outcome == CheckOutcome.Down);

        if (evaluation.Outcome != CheckOutcome.Down || !wasHealthy)
            return evaluation;

        var verdict = recentChecks.Evaluate(resource.Id, now);
        if (!verdict.IsLocalProblem)
            return evaluation;

        logger.LogWarning("{Resource}: falla ignorada. {Reason}", resource.Name, MassFailureRule.Describe(verdict));
        return evaluation with { Outcome = CheckOutcome.Inconclusive, Summary = MassFailureRule.Describe(verdict) };
    }

    private async Task<IReadOnlyList<ProbeResult>> RunProbesAsync(Resource resource, CancellationToken cancellationToken)
    {
        // Las pruebas de un mismo recurso corren en paralelo: son pocas (máx. 8) y muy livianas.
        var tasks = resource.Probes.Select(async probe =>
        {
            try
            {
                return await probeRunner.RunAsync(resource.Host, probe, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                // Defensa extra: un error del sondeo nunca debe tumbar el ciclo.
                logger.LogWarning(ex, "Error inesperado en la prueba {Probe} de {Resource}", probe.Describe(), resource.Name);
                return ProbeResult.Failed(probe, "error interno del sondeo");
            }
        });

        return await Task.WhenAll(tasks);
    }

    private async Task OpenIncidentAsync(Resource resource, StatusTransition transition, CheckEvaluation evaluation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // La caída empezó con el PRIMER fallo (cuando pasó a Sospechoso), no al confirmarla.
        var startedAt = transition.Previous.Status == HealthStatus.Suspect ? transition.Previous.Since : now;
        var id = await incidents.AddAsync(new Incident(0, resource.Id, startedAt, evaluation.Summary), cancellationToken);

        logger.LogWarning("CAÍDA confirmada: {Resource} — {Summary}", resource.Name, evaluation.Summary);

        var dto = await readModel.GetIncidentAsync(id, cancellationToken);
        if (dto is not null)
            await events.IncidentOpenedAsync(dto, cancellationToken);
    }

    private async Task CloseIncidentAsync(Resource resource, StatusTransition transition, CheckEvaluation evaluation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var open = await incidents.GetOpenAsync(resource.Id, cancellationToken);
        if (open is null)
            return;

        // Volvió a responder desde que entró en Recuperándose.
        var endedAt = transition.Previous.Status == HealthStatus.Recovering ? transition.Previous.Since : now;
        if (endedAt < open.StartedAt)
            endedAt = now;

        // Para la bitácora: qué respondió al volver (ej. "Ping 2 ms; RDP (3389): responde").
        await incidents.CloseAsync(open.Id, endedAt, evaluation.Summary, cancellationToken);

        logger.LogInformation("Recuperado: {Resource} tras {Duration}", resource.Name, endedAt - open.StartedAt);

        var dto = await readModel.GetIncidentAsync(open.Id, cancellationToken);
        if (dto is not null)
            await events.IncidentClosedAsync(dto, cancellationToken);
    }
}
