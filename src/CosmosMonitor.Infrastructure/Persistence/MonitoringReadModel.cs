using CosmosMonitor.Application.Queries;
using Dapper;
using Microsoft.Data.SqlClient;

namespace CosmosMonitor.Infrastructure.Persistence;

/// <summary>
/// Consultas para pantallas y gráficos.
///
/// La disponibilidad se calcula con las CAÍDAS CONFIRMADAS (incidentes), no con fallos sueltos:
/// un ping perdido que se descartó como falsa alarma no baja el porcentaje.
/// </summary>
public sealed class MonitoringReadModel(SqlConnectionFactory factory, TimeProvider clock) : IMonitoringReadModel
{
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(90);
    private static readonly DateTimeOffset BucketOrigin = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private const string StatusSelect = """
        SELECT r.id, r.name, r.host, r.kind, r.group_name, r.is_active, r.probes_json, r.created_at,
               r.parent_id, p.name AS parent_name, r.priority, r.bell_enabled, r.muted_until, r.on_call_note,
               r.depends_on_id, dep.name AS depends_on_name,
               h.status, h.since, h.last_checked_at, h.last_latency_ms, h.last_summary, h.last_probes_json
          FROM dbo.resources r
          LEFT JOIN dbo.resources p ON p.id = r.parent_id
          LEFT JOIN dbo.resources dep ON dep.id = r.depends_on_id
          LEFT JOIN dbo.health_states h ON h.resource_id = r.id
        """;

    // LEFT JOIN: las caídas de un recurso borrado se siguen mostrando con el nombre que tenía.
    private const string IncidentSelect = """
        SELECT i.id, i.resource_id,
               COALESCE(r.name, i.resource_name, N'Recurso borrado') AS resource_name,
               COALESCE(r.host, i.resource_host) AS resource_host,
               i.started_at, i.ended_at, i.cause, i.recovery_summary
          FROM dbo.incidents i
          LEFT JOIN dbo.resources r ON r.id = i.resource_id
        """;

    private const string AlertSelect = """
        SELECT a.*, r.name AS resource_name
          FROM dbo.alerts a
          JOIN dbo.resources r ON r.id = a.resource_id
        """;

    public async Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.OpenAsync(cancellationToken);

        var resources = (await db.QueryAsync<ResourceStatusRow>(new CommandDefinition(
                StatusSelect + " ORDER BY r.group_name, r.name;", cancellationToken: cancellationToken)))
            .Select(r => r.ToStatusDto())
            .ToList();

        var counts = await db.QuerySingleAsync<(int open_incidents, int active_alerts, int unacknowledged)>(new CommandDefinition("""
            SELECT (SELECT COUNT(*) FROM dbo.incidents WHERE ended_at IS NULL) AS open_incidents,
                   (SELECT COUNT(*) FROM dbo.alerts WHERE resolved_at IS NULL) AS active_alerts,
                   (SELECT COUNT(*) FROM dbo.alerts WHERE resolved_at IS NULL AND acknowledged_at IS NULL) AS unacknowledged;
            """, cancellationToken: cancellationToken));

        var availability = await GetAvailabilityAsync(db, TimeSpan.FromHours(24), null, now, cancellationToken);
        var activeValues = resources
            .Where(r => r.IsActive && availability.TryGetValue(r.Id, out var v) && v is not null)
            .Select(r => availability[r.Id]!.Value)
            .ToList();

        int Count(params string[] statuses) => resources.Count(r => statuses.Contains(r.Status));

        return new DashboardDto(
            now,
            Total: resources.Count,
            Up: Count("Up"),
            Slow: Count("Slow"),
            Down: Count("Down"),
            Confirming: Count("Suspect", "Recovering"),
            Pending: Count("Pending"),
            Paused: Count("Paused"),
            Availability24h: activeValues.Count == 0 ? null : Math.Round(activeValues.Average(), 3),
            OpenIncidents: counts.open_incidents,
            ActiveAlerts: counts.active_alerts,
            UnacknowledgedAlerts: counts.unacknowledged,
            Resources: resources);
    }

    public async Task<ResourceDetailDto?> GetResourceDetailAsync(int resourceId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        await using var db = await factory.OpenAsync(cancellationToken);

        var row = await db.QuerySingleOrDefaultAsync<ResourceStatusRow>(new CommandDefinition(
            StatusSelect + " WHERE r.id = @resourceId;", new { resourceId }, cancellationToken: cancellationToken));
        if (row is null)
            return null;

        var d24 = await GetAvailabilityAsync(db, TimeSpan.FromHours(24), resourceId, now, cancellationToken);
        var d7 = await GetAvailabilityAsync(db, TimeSpan.FromDays(7), resourceId, now, cancellationToken);
        var d30 = await GetAvailabilityAsync(db, TimeSpan.FromDays(30), resourceId, now, cancellationToken);

        var checks = await db.QueryAsync<CheckRow>(new CommandDefinition("""
            SELECT TOP (50) checked_at, outcome, latency_ms, summary
              FROM dbo.check_results
             WHERE resource_id = @resourceId
             ORDER BY checked_at DESC;
            """, new { resourceId }, cancellationToken: cancellationToken));

        var incidents = await db.QueryAsync<IncidentRow>(new CommandDefinition(
            $"{IncidentSelect} WHERE i.resource_id = @resourceId ORDER BY i.started_at DESC OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY;",
            new { resourceId }, cancellationToken: cancellationToken));

        var alerts = await db.QueryAsync<AlertRow>(new CommandDefinition(
            $"{AlertSelect} WHERE a.resource_id = @resourceId ORDER BY a.created_at DESC OFFSET 0 ROWS FETCH NEXT 20 ROWS ONLY;",
            new { resourceId }, cancellationToken: cancellationToken));

        return new ResourceDetailDto(
            row.ToStatusDto(),
            new AvailabilityDto(d24.GetValueOrDefault(resourceId), d7.GetValueOrDefault(resourceId), d30.GetValueOrDefault(resourceId)),
            checks.Select(c => new CheckDto(c.checked_at, c.outcome, c.latency_ms, c.summary)).ToList(),
            incidents.Select(i => i.ToDto(now)).ToList(),
            alerts.Select(a => a.ToDto()).ToList(),
            []);
    }

    public async Task<IReadOnlyList<LatencyPointDto>> GetLatencySeriesAsync(int resourceId, TimeSpan range, CancellationToken cancellationToken)
    {
        if (range <= TimeSpan.Zero)
            range = TimeSpan.FromHours(24);
        if (range > MaxRange)
            range = MaxRange;

        var from = clock.GetUtcNow() - range;
        await using var db = await factory.OpenAsync(cancellationToken);

        IEnumerable<LatencyRow> rows;
        if (range <= TimeSpan.FromHours(24))
        {
            // Hasta 24 h: detalle agrupado en ~300 puntos (1 h → 1 min, 6 h → 2 min, 24 h → 5 min).
            var bucketMinutes = Math.Max(1, (int)Math.Ceiling(range.TotalMinutes / 300));
            rows = await db.QueryAsync<LatencyRow>(new CommandDefinition("""
                SELECT DATE_BUCKET(MINUTE, @bucketMinutes, checked_at, @origin) AS bucket,
                       AVG(latency_ms) AS avg_ms,
                       MAX(latency_ms) AS max_ms,
                       COUNT(*) AS checks,
                       SUM(CASE WHEN outcome = 'Down' THEN 1 ELSE 0 END) AS failures
                  FROM dbo.check_results
                 WHERE resource_id = @resourceId AND checked_at >= @from
                 GROUP BY DATE_BUCKET(MINUTE, @bucketMinutes, checked_at, @origin)
                 ORDER BY bucket;
                """, new { resourceId, from, bucketMinutes, origin = BucketOrigin }, cancellationToken: cancellationToken));
        }
        else
        {
            // Rangos largos: resúmenes por hora.
            rows = await db.QueryAsync<LatencyRow>(new CommandDefinition("""
                SELECT hour_start AS bucket,
                       latency_sum_ms / NULLIF(latency_count, 0) AS avg_ms,
                       latency_max_ms AS max_ms,
                       checks,
                       checks - ok_checks AS failures
                  FROM dbo.hourly_stats
                 WHERE resource_id = @resourceId AND hour_start >= @from
                 ORDER BY hour_start;
                """, new { resourceId, from }, cancellationToken: cancellationToken));
        }

        return rows.Select(r => new LatencyPointDto(r.bucket, Round(r.avg_ms), Round(r.max_ms), r.checks, r.failures)).ToList();
    }

    public async Task<IReadOnlyList<IncidentDto>> GetIncidentsAsync(bool openOnly, int take, CancellationToken cancellationToken, HistoryFilter? filter = null)
    {
        var now = clock.GetUtcNow();
        take = Math.Clamp(take, 1, 500);
        filter ??= new HistoryFilter();
        var minSeconds = filter.MinDurationMinutes is > 0 ? filter.MinDurationMinutes.Value * 60 : (int?)null;

        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<IncidentRow>(new CommandDefinition(
            $"""
            {IncidentSelect}
             WHERE (@openOnly = 0 OR i.ended_at IS NULL)
               AND (@from IS NULL OR i.started_at >= @from)
               AND (@to IS NULL OR i.started_at < @to)
               AND (@resourceId IS NULL OR i.resource_id = @resourceId)
               AND (@minSeconds IS NULL OR DATEDIFF_BIG(SECOND, i.started_at, COALESCE(i.ended_at, @now)) >= @minSeconds)
             ORDER BY i.started_at DESC OFFSET 0 ROWS FETCH NEXT @take ROWS ONLY;
            """,
            new { openOnly, take, from = filter.From, to = filter.To, resourceId = filter.ResourceId, minSeconds, now }, cancellationToken: cancellationToken));

        return rows.Select(r => r.ToDto(now)).ToList();
    }

    public async Task<IncidentDto?> GetIncidentAsync(long incidentId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<IncidentRow>(new CommandDefinition(
            $"{IncidentSelect} WHERE i.id = @incidentId;", new { incidentId }, cancellationToken: cancellationToken));
        return row?.ToDto(clock.GetUtcNow());
    }

    public async Task<IReadOnlyList<BriefFailureDto>> GetBriefFailuresAsync(int take, HistoryFilter filter, CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 500);
        var now = clock.GetUtcNow();
        // Los chequeos se guardan 7 días: más atrás no hay de dónde deducir fallas breves.
        var from = filter.From ?? now.AddDays(-7);
        var to = filter.To ?? now.AddMinutes(1);

        // "Islas" de chequeos fallidos seguidos que NO forman parte de una caída confirmada
        // y que terminaron con un chequeo bueno (se recuperaron solas).
        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<BriefFailureRow>(new CommandDefinition("""
            WITH c AS (
                SELECT resource_id, checked_at, outcome,
                       ROW_NUMBER() OVER (PARTITION BY resource_id ORDER BY checked_at)
                     - ROW_NUMBER() OVER (PARTITION BY resource_id, CASE WHEN outcome = 'Down' THEN 1 ELSE 0 END ORDER BY checked_at) AS grp
                  FROM dbo.check_results
                 WHERE checked_at >= @from AND checked_at < @to
                   AND (@resourceId IS NULL OR resource_id = @resourceId)
            ),
            runs AS (
                SELECT resource_id, MIN(checked_at) AS started_at, MAX(checked_at) AS last_failed_at, COUNT(*) AS failures
                  FROM c
                 WHERE outcome = 'Down'
                 GROUP BY resource_id, grp
            )
            SELECT TOP (@take)
                   ru.resource_id, r.name AS resource_name, r.host AS resource_host,
                   ru.started_at, nxt.checked_at AS recovered_at, ru.failures,
                   first_fail.summary AS cause, nxt.summary AS recovery_summary
              FROM runs ru
              JOIN dbo.resources r ON r.id = ru.resource_id
             CROSS APPLY (SELECT TOP (1) f.summary FROM dbo.check_results f
                           WHERE f.resource_id = ru.resource_id AND f.checked_at = ru.started_at) first_fail
             CROSS APPLY (SELECT TOP (1) n.checked_at, n.summary FROM dbo.check_results n
                           WHERE n.resource_id = ru.resource_id AND n.checked_at > ru.last_failed_at
                           ORDER BY n.checked_at) nxt
             WHERE NOT EXISTS (SELECT 1 FROM dbo.incidents i
                                WHERE i.resource_id = ru.resource_id
                                  AND i.started_at <= ru.last_failed_at
                                  AND (i.ended_at IS NULL OR i.ended_at >= ru.started_at))
             ORDER BY ru.started_at DESC;
            """, new { take, from, to, resourceId = filter.ResourceId }, commandTimeout: 60, cancellationToken: cancellationToken));

        return rows.Select(r => new BriefFailureDto(
            r.resource_id, r.resource_name, r.resource_host, r.started_at, r.recovered_at,
            Math.Max(0, (r.recovered_at - r.started_at).TotalSeconds), r.failures, r.cause, r.recovery_summary)).ToList();
    }

    public async Task<IReadOnlyList<TimelineDto>> GetTimelinesAsync(TimeSpan range, int? resourceId, CancellationToken cancellationToken)
    {
        if (range <= TimeSpan.Zero || range > MaxRange)
            range = TimeSpan.FromHours(24);

        var to = clock.GetUtcNow();
        var from = to - range;
        await using var db = await factory.OpenAsync(cancellationToken);

        var seen = (await db.QueryAsync<(int resource_id, DateTimeOffset first_seen)>(new CommandDefinition("""
            SELECT resource_id, MIN(first_check_at) AS first_seen
              FROM dbo.hourly_stats
             WHERE (@resourceId IS NULL OR resource_id = @resourceId)
             GROUP BY resource_id;
            """, new { resourceId }, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.resource_id, r => r.first_seen);

        var down = (await db.QueryAsync<(int resource_id, DateTimeOffset started_at, DateTimeOffset? ended_at)>(new CommandDefinition("""
            SELECT resource_id, started_at, ended_at
              FROM dbo.incidents
             WHERE started_at < @to AND (ended_at IS NULL OR ended_at > @from)
               AND (@resourceId IS NULL OR resource_id = @resourceId)
             ORDER BY started_at;
            """, new { resourceId, from, to }, cancellationToken: cancellationToken)))
            .ToLookup(r => r.resource_id);

        var ids = await db.QueryAsync<int>(new CommandDefinition(
            "SELECT id FROM dbo.resources WHERE (@resourceId IS NULL OR id = @resourceId);", new { resourceId }, cancellationToken: cancellationToken));

        return ids.Select(id => new TimelineDto(
                id, from, to,
                seen.TryGetValue(id, out var first) ? (first > from ? first : from) : null,
                down[id].Select(d => new DownIntervalDto(d.started_at < from ? from : d.started_at, d.ended_at)).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<AlertDto>> GetAlertsAsync(bool activeOnly, int take, CancellationToken cancellationToken, HistoryFilter? filter = null)
    {
        take = Math.Clamp(take, 1, 500);
        filter ??= new HistoryFilter();
        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<AlertRow>(new CommandDefinition(
            $"""
            {AlertSelect}
             WHERE (@activeOnly = 0 OR a.resolved_at IS NULL)
               AND (@from IS NULL OR a.created_at >= @from)
               AND (@to IS NULL OR a.created_at < @to)
               AND (@resourceId IS NULL OR a.resource_id = @resourceId)
             ORDER BY a.created_at DESC OFFSET 0 ROWS FETCH NEXT @take ROWS ONLY;
            """,
            new { activeOnly, take, from = filter.From, to = filter.To, resourceId = filter.ResourceId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToDto()).ToList();
    }

    public async Task<AlertDto?> GetAlertAsync(long alertId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<AlertRow>(new CommandDefinition(
            $"{AlertSelect} WHERE a.id = @alertId;", new { alertId }, cancellationToken: cancellationToken));
        return row?.ToDto();
    }

    /// <summary>
    /// Disponibilidad (%) por recurso en el rango: 100 × (1 − tiempo caído / tiempo observado).
    /// El tiempo observado empieza en la primera verificación dentro del rango, no antes.
    /// </summary>
    private static async Task<Dictionary<int, double?>> GetAvailabilityAsync(
        SqlConnection db, TimeSpan range, int? resourceId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var from = now - range;
        var rows = await db.QueryAsync<(int resource_id, long observed_ms, double down_ms)>(new CommandDefinition("""
            WITH seen AS (
                SELECT resource_id, MIN(first_check_at) AS first_seen
                  FROM dbo.hourly_stats
                 WHERE (@resourceId IS NULL OR resource_id = @resourceId)
                 GROUP BY resource_id
            ),
            down AS (
                SELECT resource_id,
                       SUM(CAST(DATEDIFF_BIG(MILLISECOND,
                                    CASE WHEN started_at > @from THEN started_at ELSE @from END,
                                    CASE WHEN ended_at IS NULL OR ended_at > @now THEN @now ELSE ended_at END) AS FLOAT)) AS down_ms
                  FROM dbo.incidents
                 WHERE started_at < @now
                   AND (ended_at IS NULL OR ended_at > @from)
                   AND (@resourceId IS NULL OR resource_id = @resourceId)
                 GROUP BY resource_id
            )
            SELECT s.resource_id,
                   DATEDIFF_BIG(MILLISECOND, CASE WHEN s.first_seen > @from THEN s.first_seen ELSE @from END, @now) AS observed_ms,
                   ISNULL(d.down_ms, 0) AS down_ms
              FROM seen s
              LEFT JOIN down d ON d.resource_id = s.resource_id;
            """, new { resourceId, from, now }, cancellationToken: cancellationToken));

        return rows.ToDictionary(
            r => r.resource_id,
            r => r.observed_ms <= 0
                ? (double?)null
                : Math.Round(100 * Math.Clamp(1 - r.down_ms / r.observed_ms, 0, 1), 3));
    }

    private static double? Round(double? value) => value is null ? null : Math.Round(value.Value, 1);
}
