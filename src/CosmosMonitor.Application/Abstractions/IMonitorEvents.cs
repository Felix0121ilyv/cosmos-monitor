using CosmosMonitor.Application.Queries;

namespace CosmosMonitor.Application.Abstractions;

/// <summary>Publica en vivo lo que pasa (la implementación usa SignalR).</summary>
public interface IMonitorEvents
{
    Task ResourceUpdatedAsync(ResourceStatusDto status, CancellationToken cancellationToken);
    Task IncidentOpenedAsync(IncidentDto incident, CancellationToken cancellationToken);
    Task IncidentClosedAsync(IncidentDto incident, CancellationToken cancellationToken);

    /// <summary>Nueva alerta: el frontend muestra el aviso con su color, sonido y notificación.</summary>
    Task AlertRaisedAsync(AlertDto alert, CancellationToken cancellationToken);

    /// <summary>Alerta marcada como "Enterado" o resuelta.</summary>
    Task AlertChangedAsync(AlertDto alert, CancellationToken cancellationToken);
}
