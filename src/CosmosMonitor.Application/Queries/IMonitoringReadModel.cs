namespace CosmosMonitor.Application.Queries;

/// <summary>
/// Filtro de búsqueda avanzada para el historial y las alertas.
/// From/To: rango por fecha de inicio [From, To). MinDurationMinutes: solo caídas que duraron al menos eso.
/// </summary>
public sealed record HistoryFilter(DateTimeOffset? From = null, DateTimeOffset? To = null, int? ResourceId = null, int? MinDurationMinutes = null)
{
    public bool IsEmpty => From is null && To is null && ResourceId is null && MinDurationMinutes is null;
}

/// <summary>
/// Consultas de solo lectura para pantallas y gráficos.
/// Se implementan directo en SQL (infraestructura) porque son agregados, no reglas de negocio.
/// El diagnóstico lo agrega <see cref="MonitoringQueries"/>, no esta interfaz.
/// </summary>
public interface IMonitoringReadModel
{
    Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken);

    /// <summary>Detalle sin diagnóstico ni hijos (los completa <see cref="MonitoringQueries"/>).</summary>
    Task<ResourceDetailDto?> GetResourceDetailAsync(int resourceId, CancellationToken cancellationToken);

    /// <summary>Serie de latencia: detalle agrupado hasta 24 h, promedio por hora para rangos mayores.</summary>
    Task<IReadOnlyList<LatencyPointDto>> GetLatencySeriesAsync(int resourceId, TimeSpan range, CancellationToken cancellationToken);

    /// <summary>Caídas confirmadas, de la más reciente a la más antigua, con filtro opcional (solo lectura).</summary>
    Task<IReadOnlyList<IncidentDto>> GetIncidentsAsync(bool openOnly, int take, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<IncidentDto?> GetIncidentAsync(long incidentId, CancellationToken cancellationToken);

    /// <summary>Fallas breves (se recuperaron solas, sin llegar a caída confirmada), de la más reciente a la más antigua.</summary>
    Task<IReadOnlyList<BriefFailureDto>> GetBriefFailuresAsync(int take, HistoryFilter filter, CancellationToken cancellationToken);

    /// <summary>Líneas de tiempo (caídas confirmadas) de todos los recursos o de uno, en el rango.</summary>
    Task<IReadOnlyList<TimelineDto>> GetTimelinesAsync(TimeSpan range, int? resourceId, CancellationToken cancellationToken);

    /// <summary>Alertas, de la más reciente a la más antigua, con filtro opcional (la duración mínima no aplica).</summary>
    Task<IReadOnlyList<AlertDto>> GetAlertsAsync(bool activeOnly, int take, CancellationToken cancellationToken, HistoryFilter? filter = null);
    Task<AlertDto?> GetAlertAsync(long alertId, CancellationToken cancellationToken);
}
