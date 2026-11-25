using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Resources;
using Dapper;

namespace CosmosMonitor.Infrastructure.Persistence;

public sealed class ResourceRepository(SqlConnectionFactory factory, TimeProvider clock) : IResourceRepository
{
    public async Task<IReadOnlyList<Resource>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<ResourceRow>(new CommandDefinition(
            "SELECT * FROM dbo.resources ORDER BY name", cancellationToken: cancellationToken));
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<Resource?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<ResourceRow>(new CommandDefinition(
            "SELECT * FROM dbo.resources WHERE id = @id", new { id }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task<int> AddAsync(Resource resource, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.resources (name, host, kind, group_name, is_active, probes_json, created_at,
                                       parent_id, priority, bell_enabled, muted_until, on_call_note, depends_on_id)
            OUTPUT INSERTED.id
            VALUES (@Name, @Host, @Kind, @Group, @IsActive, @ProbesJson, @CreatedAt,
                    @ParentId, @Priority, @BellEnabled, @MutedUntil, @OnCallNote, @DependsOnId);
            """, Params(resource, clock.GetUtcNow()), cancellationToken: cancellationToken));
    }

    public async Task<bool> UpdateAsync(Resource resource, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var affected = await db.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.resources
               SET name = @Name, host = @Host, kind = @Kind, group_name = @Group,
                   is_active = @IsActive, probes_json = @ProbesJson,
                   parent_id = @ParentId, priority = @Priority, bell_enabled = @BellEnabled,
                   muted_until = @MutedUntil, on_call_note = @OnCallNote, depends_on_id = @DependsOnId
             WHERE id = @Id;
            """, Params(resource, clock.GetUtcNow()), cancellationToken: cancellationToken));
        return affected > 0;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        // Los hijos quedan sin servidor (SQL Server no permite ON DELETE SET NULL en una auto-referencia).
        // Estado y chequeos se borran por ON DELETE CASCADE; las alertas, aquí.
        // Las CAÍDAS se conservan (bitácora): la FK pasa a NULL y quedan con el nombre que tenía el recurso.
        // Una caída abierta se cierra, porque ya nadie la va a vigilar.
        await using var db = await factory.OpenAsync(cancellationToken);
        var affected = await db.ExecuteScalarAsync<int>(new CommandDefinition("""
            SET XACT_ABORT ON;
            BEGIN TRAN;
                UPDATE dbo.resources SET parent_id = NULL WHERE parent_id = @id;
                UPDATE dbo.resources SET depends_on_id = NULL WHERE depends_on_id = @id;
                DELETE FROM dbo.alerts WHERE resource_id = @id;
                UPDATE i SET i.resource_name = COALESCE(i.resource_name, r.name), i.resource_host = COALESCE(i.resource_host, r.host)
                  FROM dbo.incidents i JOIN dbo.resources r ON r.id = i.resource_id
                 WHERE i.resource_id = @id;
                UPDATE dbo.incidents
                   SET ended_at = SYSDATETIMEOFFSET(),
                       recovery_summary = N'Se dejó de vigilar: el recurso se borró del inventario.'
                 WHERE resource_id = @id AND ended_at IS NULL;
                DELETE FROM dbo.resources WHERE id = @id;
                SELECT @@ROWCOUNT;
            COMMIT;
            """, new { id }, cancellationToken: cancellationToken));
        return affected > 0;
    }

    private static object Params(Resource r, DateTimeOffset createdAt) => new
    {
        r.Id,
        r.Name,
        r.Host,
        Kind = r.Kind.ToString(),
        r.Group,
        r.IsActive,
        ProbesJson = Mapping.SerializeProbes(r.Probes),
        CreatedAt = createdAt.Utc(),
        r.ParentId,
        Priority = r.Alerting.Priority.ToString(),
        r.Alerting.BellEnabled,
        MutedUntil = r.Alerting.MutedUntil?.Utc(),
        r.Alerting.OnCallNote,
        r.DependsOnId,
    };
}

public sealed class HealthStateRepository(SqlConnectionFactory factory) : IHealthStateRepository
{
    public async Task<HealthState?> GetAsync(int resourceId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<HealthStateRow>(new CommandDefinition(
            "SELECT * FROM dbo.health_states WHERE resource_id = @resourceId", new { resourceId }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task SaveAsync(int resourceId, HealthState state, IReadOnlyList<ProbeOutcome>? lastProbes, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition("""
            SET XACT_ABORT ON;
            BEGIN TRAN;
                UPDATE dbo.health_states WITH (UPDLOCK, SERIALIZABLE)
                   SET status = @status, since = @since, failures = @failures, successes = @successes,
                       last_checked_at = @lastCheckedAt, last_latency_ms = @lastLatencyMs, last_summary = @lastSummary,
                       last_probes_json = COALESCE(@lastProbesJson, last_probes_json)
                 WHERE resource_id = @resourceId;

                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.health_states (resource_id, status, since, failures, successes, last_checked_at, last_latency_ms, last_summary, last_probes_json)
                    VALUES (@resourceId, @status, @since, @failures, @successes, @lastCheckedAt, @lastLatencyMs, @lastSummary, @lastProbesJson);
            COMMIT;
            """, new
        {
            resourceId,
            status = state.Status.ToString(),
            since = state.Since.Utc(),
            failures = state.ConsecutiveFailures,
            successes = state.ConsecutiveSuccesses,
            lastCheckedAt = state.LastCheckedAt?.Utc(),
            lastLatencyMs = state.LastLatency?.TotalMilliseconds,
            lastSummary = Truncate(state.LastSummary, 1000),
            lastProbesJson = lastProbes is null ? null : Mapping.SerializeOutcomes(lastProbes),
        }, cancellationToken: cancellationToken));
    }

    internal static string? Truncate(string? value, int max) =>
        value is null || value.Length <= max ? value : value[..(max - 1)] + "…";
}

public sealed class CheckHistoryRepository(SqlConnectionFactory factory) : ICheckHistoryRepository
{
    public async Task AddAsync(int resourceId, DateTimeOffset checkedAt, CheckEvaluation evaluation, CancellationToken cancellationToken)
    {
        var at = checkedAt.Utc();
        var hour = new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, 0, 0, TimeSpan.Zero);
        var latency = evaluation.Latency?.TotalMilliseconds;

        // Detalle + resumen por hora en una sola transacción.
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition("""
            SET XACT_ABORT ON;
            BEGIN TRAN;
                INSERT INTO dbo.check_results (resource_id, checked_at, outcome, latency_ms, summary, probes_json)
                VALUES (@resourceId, @at, @outcome, @latency, @summary, @probesJson);

                UPDATE dbo.hourly_stats WITH (UPDLOCK, SERIALIZABLE)
                   SET checks         = checks + 1,
                       ok_checks      = ok_checks + @okCount,
                       latency_sum_ms = latency_sum_ms + ISNULL(@latency, 0),
                       latency_count  = latency_count + CASE WHEN @latency IS NULL THEN 0 ELSE 1 END,
                       latency_max_ms = CASE
                                            WHEN @latency IS NULL THEN latency_max_ms
                                            WHEN latency_max_ms IS NULL OR @latency > latency_max_ms THEN @latency
                                            ELSE latency_max_ms
                                        END,
                       first_check_at = CASE WHEN @at < first_check_at THEN @at ELSE first_check_at END
                 WHERE resource_id = @resourceId AND hour_start = @hour;

                IF @@ROWCOUNT = 0
                    INSERT INTO dbo.hourly_stats (resource_id, hour_start, checks, ok_checks, latency_sum_ms, latency_count, latency_max_ms, first_check_at)
                    VALUES (@resourceId, @hour, 1, @okCount, ISNULL(@latency, 0), CASE WHEN @latency IS NULL THEN 0 ELSE 1 END, @latency, @at);
            COMMIT;
            """, new
        {
            resourceId,
            at,
            hour,
            outcome = evaluation.Outcome.ToString(),
            latency,
            okCount = evaluation.Outcome is CheckOutcome.Up or CheckOutcome.Slow ? 1 : 0,
            summary = HealthStateRepository.Truncate(evaluation.Summary, 1000),
            probesJson = Mapping.SerializeResults(evaluation.Results),
        }, cancellationToken: cancellationToken));
    }

    public async Task PurgeAsync(DateTimeOffset rawOlderThan, DateTimeOffset hourlyOlderThan, CancellationToken cancellationToken)
    {
        // Las caídas (incidentes) y sus alertas NO se borran: son la bitácora y ocupan muy poco.
        // Solo se limpian los chequeos crudos y los promedios por hora.
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition("""
            DELETE FROM dbo.check_results WHERE checked_at < @raw;
            DELETE FROM dbo.hourly_stats  WHERE hour_start < @hourly;
            """, new { raw = rawOlderThan.Utc(), hourly = hourlyOlderThan.Utc() }, commandTimeout: 300, cancellationToken: cancellationToken));
    }
}

public sealed class IncidentRepository(SqlConnectionFactory factory) : IIncidentRepository
{
    public async Task<Incident?> GetOpenAsync(int resourceId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QueryFirstOrDefaultAsync<IncidentRow>(new CommandDefinition("""
            SELECT TOP (1) id, resource_id, N'' AS resource_name, started_at, ended_at, cause
              FROM dbo.incidents
             WHERE resource_id = @resourceId AND ended_at IS NULL
             ORDER BY started_at DESC;
            """, new { resourceId }, cancellationToken: cancellationToken));

        return row is null ? null : new Incident(row.id, row.resource_id ?? resourceId, row.started_at, row.cause);
    }

    public async Task<long> AddAsync(Incident incident, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.incidents (resource_id, started_at, ended_at, cause, resource_name, resource_host)
            OUTPUT INSERTED.id
            SELECT @ResourceId, @startedAt, @endedAt, @cause, r.name, r.host
              FROM dbo.resources r
             WHERE r.id = @ResourceId;
            """, new
        {
            incident.ResourceId,
            startedAt = incident.StartedAt.Utc(),
            endedAt = incident.EndedAt?.Utc(),
            cause = HealthStateRepository.Truncate(incident.Cause, 1000),
        }, cancellationToken: cancellationToken));
    }

    public async Task CloseAsync(long incidentId, DateTimeOffset endedAt, string? recoverySummary, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.incidents SET ended_at = @endedAt, recovery_summary = @recoverySummary WHERE id = @incidentId AND ended_at IS NULL;",
            new { incidentId, endedAt = endedAt.Utc(), recoverySummary = recoverySummary is null ? null : HealthStateRepository.Truncate(recoverySummary, 1000) },
            cancellationToken: cancellationToken));
    }
}
