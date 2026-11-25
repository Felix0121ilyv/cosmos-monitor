using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Queries;
using Microsoft.AspNetCore.SignalR;

namespace CosmosMonitor.Api.Realtime;

/// <summary>
/// Canal en vivo hacia el frontend (requiere sesión iniciada). Solo emite; el cliente no invoca métodos.
/// Eventos: "resourceUpdated", "incidentOpened", "incidentClosed", "alertRaised", "alertChanged".
/// </summary>
public sealed class MonitorHub : Hub;

/// <summary>Implementación de <see cref="IMonitorEvents"/> con SignalR.</summary>
public sealed class SignalRMonitorEvents(IHubContext<MonitorHub> hub) : IMonitorEvents
{
    public Task ResourceUpdatedAsync(ResourceStatusDto status, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("resourceUpdated", status, cancellationToken);

    public Task IncidentOpenedAsync(IncidentDto incident, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("incidentOpened", incident, cancellationToken);

    public Task IncidentClosedAsync(IncidentDto incident, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("incidentClosed", incident, cancellationToken);

    public Task AlertRaisedAsync(AlertDto alert, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("alertRaised", alert, cancellationToken);

    public Task AlertChangedAsync(AlertDto alert, CancellationToken cancellationToken) =>
        hub.Clients.All.SendAsync("alertChanged", alert, cancellationToken);
}
