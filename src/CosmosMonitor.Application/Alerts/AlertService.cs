using System.Text;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Application.Alerts;

/// <summary>
/// Decide cuándo avisar de una caída y con qué mensaje.
///
///  - Solo avisa si la campana está activa y no está silenciada.
///  - Espera según la prioridad (Baja 5 min … Crítica 15 s) desde el primer fallo.
///  - Si el servidor del recurso está caído, NO avisa por el sitio: el aviso del servidor ya lo incluye.
///  - Al recuperarse, la alerta se resuelve sola.
/// </summary>
public sealed class AlertService(
    IAlertRepository alerts,
    IIncidentRepository incidents,
    IHealthStateRepository states,
    MonitoringQueries queries,
    IMonitoringReadModel read,
    IMonitorEvents events,
    TimeProvider clock,
    ILogger<AlertService> logger)
{
    public static string PriorityLabel(AlertPriority p) => p switch
    {
        AlertPriority.Low => "BAJA",
        AlertPriority.Medium => "MEDIA",
        AlertPriority.High => "ALTA",
        AlertPriority.Critical => "CRÍTICA",
        _ => p.ToString().ToUpperInvariant(),
    };

    /// <summary>Se llama después de cada verificación de un recurso.</summary>
    public async Task EvaluateAsync(Resource resource, StatusTransition transition, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        if (!transition.Current.CountsAsDown)
        {
            await ResolveOpenAlertsAsync(resource.Id, now, cancellationToken);
            return;
        }

        if (transition.Current.Status != HealthStatus.Down)
            return; // Recuperándose: no se crea una alerta nueva.

        var incident = await incidents.GetOpenAsync(resource.Id, cancellationToken);
        if (incident is null)
            return;

        if (await alerts.GetByIncidentAsync(incident.Id, cancellationToken) is not null)
            return; // Ya se avisó de esta caída.

        if (!resource.Alerting.ShouldNotify(now))
            return;

        var policy = AlertPolicy.For(resource.Alerting.Priority);
        if (now - incident.StartedAt < policy.AlertAfter)
            return;

        // Correlación: si el servidor que lo aloja está caído o en verificación, el aviso es del servidor.
        if (resource.ParentId is { } parentId)
        {
            var parentState = await states.GetAsync(parentId, cancellationToken);
            if (parentState is { Status: HealthStatus.Down or HealthStatus.Recovering or HealthStatus.Suspect })
                return;
        }

        var status = await queries.GetResourceStatusAsync(resource.Id, cancellationToken);
        var (title, message) = Compose(resource, status);

        var alert = new Alert(0, resource.Id, incident.Id, resource.Alerting.Priority, title, message, now);
        var id = await alerts.AddAsync(alert, cancellationToken);
        logger.LogWarning("ALERTA {Priority}: {Title}", resource.Alerting.Priority, title);

        if (await read.GetAlertAsync(id, cancellationToken) is { } dto)
            await events.AlertRaisedAsync(dto, cancellationToken);
    }

    public async Task<AlertDto?> AcknowledgeAsync(long alertId, string user, CancellationToken cancellationToken)
    {
        var alert = await alerts.GetAsync(alertId, cancellationToken);
        if (alert is null)
            return null;

        alert.Acknowledge(user, clock.GetUtcNow());
        await alerts.UpdateAsync(alert, cancellationToken);

        var dto = await read.GetAlertAsync(alertId, cancellationToken);
        if (dto is not null)
            await events.AlertChangedAsync(dto, cancellationToken);
        return dto;
    }

    private async Task ResolveOpenAlertsAsync(int resourceId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var alert in await alerts.GetUnresolvedAsync(resourceId, cancellationToken))
        {
            alert.Resolve(now);
            await alerts.UpdateAsync(alert, cancellationToken);

            if (await read.GetAlertAsync(alert.Id, cancellationToken) is { } dto)
                await events.AlertChangedAsync(dto, cancellationToken);
        }
    }

    /// <summary>Arma el título y el mensaje "qué pasó / qué no pasó / causa probable / tu nota".</summary>
    public static (string Title, string Message) Compose(Resource resource, ResourceStatusDto? status)
    {
        var diagnosis = status?.Diagnosis;
        var headline = diagnosis?.Headline ?? "No responde";
        var title = $"{PriorityLabel(resource.Alerting.Priority)} · {resource.Name} — {headline}";

        var text = new StringBuilder();
        if (diagnosis is not null)
        {
            foreach (var line in diagnosis.Happened)
                text.AppendLine($"❌ Qué pasó: {line}");
            foreach (var line in diagnosis.NotHappened)
                text.AppendLine($"✅ Qué NO pasó: {line}");
            if (!string.IsNullOrWhiteSpace(diagnosis.LikelyCause))
                text.AppendLine($"➜ Causa probable: {diagnosis.LikelyCause}");
        }
        else if (status?.LastSummary is { } summary)
        {
            text.AppendLine($"❌ Qué pasó: {summary}");
        }

        if (!string.IsNullOrWhiteSpace(resource.Alerting.OnCallNote))
            text.AppendLine($"📝 Tu nota: {resource.Alerting.OnCallNote}");

        return (title, text.ToString().TrimEnd());
    }
}
