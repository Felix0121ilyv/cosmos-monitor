using System.Text.Json;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using CosmosMonitor.Domain.Users;

namespace CosmosMonitor.Infrastructure.Persistence;

/// <summary>Conversión entre filas de SQL Server y objetos de dominio / DTOs.</summary>
internal static class Mapping
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Todas las fechas se guardan en UTC.</summary>
    public static DateTimeOffset Utc(this DateTimeOffset value) => value.ToUniversalTime();

    // ---- Pruebas ----

    private sealed record ProbeRecord(string Kind, int? Port, string? Url, int? ExpectedStatusCode, bool IsCritical, double TimeoutMs, string? ExpectedContent = null);

    public static string SerializeProbes(IEnumerable<ProbeDefinition> probes) =>
        JsonSerializer.Serialize(probes.Select(p => new ProbeRecord(
            p.Kind.ToString(), p.Port, p.Url?.ToString(), p.ExpectedStatusCode, p.IsCritical, p.Timeout.TotalMilliseconds, p.ExpectedContent)), Json);

    public static IReadOnlyList<ProbeDefinition> DeserializeProbes(string json) =>
        (JsonSerializer.Deserialize<List<ProbeRecord>>(json, Json) ?? []).Select(r =>
        {
            var timeout = TimeSpan.FromMilliseconds(r.TimeoutMs);
            return Enum.Parse<ProbeKind>(r.Kind) switch
            {
                ProbeKind.Icmp => ProbeDefinition.Icmp(timeout, r.IsCritical),
                ProbeKind.Tcp => ProbeDefinition.Tcp(r.Port ?? 0, timeout, r.IsCritical),
                ProbeKind.Http => ProbeDefinition.Http(new Uri(r.Url!), r.ExpectedStatusCode ?? 200, timeout, r.IsCritical, r.ExpectedContent),
                var k => throw new InvalidOperationException($"Tipo de prueba desconocido en la base: {k}"),
            };
        }).ToList();

    public static ProbeDto ToDto(this ProbeDefinition p) =>
        new(p.Kind.ToString(), p.Port, p.Url?.ToString(), p.ExpectedStatusCode, p.ExpectedContent, p.IsCritical, p.Timeout.TotalSeconds, p.Describe());

    // ---- Resultados de pruebas ----

    private sealed record ProbeOutcomeRecord(string Kind, string Label, bool Success, string Failure, string? Detail, double? LatencyMs, int? HttpStatusCode);

    public static string SerializeOutcomes(IEnumerable<ProbeOutcome> outcomes) =>
        JsonSerializer.Serialize(outcomes.Select(o => new ProbeOutcomeRecord(
            o.Kind.ToString(), o.Label, o.Success, o.Failure.ToString(), o.Detail, o.LatencyMs, o.HttpStatusCode)), Json);

    public static string SerializeResults(IEnumerable<ProbeResult> results) =>
        SerializeOutcomes(results.Select(ProbeOutcome.From));

    public static IReadOnlyList<ProbeOutcomeDto> DeserializeOutcomeDtos(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        return (JsonSerializer.Deserialize<List<ProbeOutcomeRecord>>(json, Json) ?? [])
            .Select(r => new ProbeOutcomeDto(r.Kind, r.Label, r.Success, r.Failure ?? nameof(FailureKind.None), r.Detail, r.LatencyMs, r.HttpStatusCode))
            .ToList();
    }

    // ---- Recursos ----

    public static Resource ToDomain(this ResourceRow row) =>
        new(row.id, row.name, row.host, Enum.Parse<ResourceKind>(row.kind), DeserializeProbes(row.probes_json), row.group_name, row.is_active,
            row.parent_id,
            new ResourceAlerting(Enum.Parse<AlertPriority>(row.priority), row.bell_enabled, row.muted_until, row.on_call_note),
            row.depends_on_id);

    public static HealthState ToDomain(this HealthStateRow row) =>
        new(Enum.Parse<HealthStatus>(row.status),
            row.since,
            row.failures,
            row.successes,
            row.last_checked_at,
            row.last_latency_ms is null ? null : TimeSpan.FromMilliseconds(row.last_latency_ms.Value),
            row.last_summary);

    public static ResourceStatusDto ToStatusDto(this ResourceStatusRow row)
    {
        // Pausado manda sobre cualquier estado; sin estado guardado = pendiente de verificar.
        var status = !row.is_active ? "Paused" : row.status ?? nameof(HealthStatus.Pending);

        return new ResourceStatusDto(
            row.id,
            row.name,
            row.host,
            row.kind,
            row.group_name,
            row.is_active,
            status,
            row.since ?? row.created_at,
            row.last_checked_at,
            row.last_latency_ms,
            row.last_summary,
            DeserializeProbes(row.probes_json).Select(p => p.ToDto()).ToList(),
            row.parent_id,
            row.parent_name,
            row.priority,
            row.bell_enabled,
            row.muted_until,
            row.on_call_note,
            DeserializeOutcomeDtos(row.last_probes_json),
            DependsOnId: row.depends_on_id,
            DependsOnName: row.depends_on_name);
    }

    public static IncidentDto ToDto(this IncidentRow row, DateTimeOffset now) =>
        new(row.id, row.resource_id, row.resource_name, row.started_at, row.ended_at,
            Math.Max(0, ((row.ended_at ?? now) - row.started_at).TotalSeconds), row.cause, row.ended_at is null,
            row.resource_host, row.recovery_summary, ResourceDeleted: row.resource_id is null);

    // ---- Alertas ----

    public static Alert ToDomain(this AlertRow row) =>
        new(row.id, row.resource_id, row.incident_id, Enum.Parse<AlertPriority>(row.priority), row.title, row.message, row.created_at,
            row.acknowledged_at, row.acknowledged_by, row.resolved_at);

    public static AlertDto ToDto(this AlertRow row)
    {
        var priority = Enum.Parse<AlertPriority>(row.priority);
        var policy = AlertPolicy.For(priority);
        // Una alerta resuelta se muestra en verde.
        var color = row.resolved_at is null ? policy.Color : AlertColor.Green;

        return new AlertDto(row.id, row.resource_id, row.resource_name, row.incident_id, row.priority, color.ToString(), row.title, row.message,
            row.created_at, row.acknowledged_at, row.acknowledged_by, row.resolved_at,
            policy.DesktopNotification, policy.Sound, policy.RepeatUntilAcknowledged);
    }

    // ---- Usuarios ----

    public static User ToDomain(this UserRow row) =>
        new(row.id, row.username, row.password_hash, Enum.Parse<UserRole>(row.role), row.created_at, row.failed_attempts, row.locked_until, row.last_login_at);
}

// Filas tal como vienen de SQL Server. Nombres en snake_case para que Dapper mapee directo.
#pragma warning disable IDE1006
internal sealed class ResourceRow
{
    public int id { get; set; }
    public string name { get; set; } = "";
    public string host { get; set; } = "";
    public string kind { get; set; } = "";
    public string? group_name { get; set; }
    public bool is_active { get; set; }
    public string probes_json { get; set; } = "[]";
    public DateTimeOffset created_at { get; set; }
    public int? parent_id { get; set; }
    public string priority { get; set; } = "Medium";
    public bool bell_enabled { get; set; }
    public DateTimeOffset? muted_until { get; set; }
    public string? on_call_note { get; set; }
    public int? depends_on_id { get; set; }
}

internal sealed class ResourceStatusRow
{
    public int id { get; set; }
    public string name { get; set; } = "";
    public string host { get; set; } = "";
    public string kind { get; set; } = "";
    public string? group_name { get; set; }
    public bool is_active { get; set; }
    public string probes_json { get; set; } = "[]";
    public DateTimeOffset created_at { get; set; }
    public int? parent_id { get; set; }
    public string? parent_name { get; set; }
    public string priority { get; set; } = "Medium";
    public bool bell_enabled { get; set; }
    public DateTimeOffset? muted_until { get; set; }
    public string? on_call_note { get; set; }
    public int? depends_on_id { get; set; }
    public string? depends_on_name { get; set; }
    public string? status { get; set; }
    public DateTimeOffset? since { get; set; }
    public DateTimeOffset? last_checked_at { get; set; }
    public double? last_latency_ms { get; set; }
    public string? last_summary { get; set; }
    public string? last_probes_json { get; set; }
}

internal sealed class HealthStateRow
{
    public string status { get; set; } = "";
    public DateTimeOffset since { get; set; }
    public int failures { get; set; }
    public int successes { get; set; }
    public DateTimeOffset? last_checked_at { get; set; }
    public double? last_latency_ms { get; set; }
    public string? last_summary { get; set; }
}

internal sealed class IncidentRow
{
    public long id { get; set; }
    /// <summary>Null si el recurso se borró del inventario (la caída se conserva).</summary>
    public int? resource_id { get; set; }
    public string resource_name { get; set; } = "";
    public string? resource_host { get; set; }
    public DateTimeOffset started_at { get; set; }
    public DateTimeOffset? ended_at { get; set; }
    public string cause { get; set; } = "";
    public string? recovery_summary { get; set; }
}

internal sealed class BriefFailureRow
{
    public int resource_id { get; set; }
    public string resource_name { get; set; } = "";
    public string resource_host { get; set; } = "";
    public DateTimeOffset started_at { get; set; }
    public DateTimeOffset recovered_at { get; set; }
    public int failures { get; set; }
    public string cause { get; set; } = "";
    public string recovery_summary { get; set; } = "";
}

internal sealed class AlertRow
{
    public long id { get; set; }
    public int resource_id { get; set; }
    public string resource_name { get; set; } = "";
    public long incident_id { get; set; }
    public string priority { get; set; } = "Medium";
    public string title { get; set; } = "";
    public string message { get; set; } = "";
    public DateTimeOffset created_at { get; set; }
    public DateTimeOffset? acknowledged_at { get; set; }
    public string? acknowledged_by { get; set; }
    public DateTimeOffset? resolved_at { get; set; }
}

internal sealed class UserRow
{
    public int id { get; set; }
    public string username { get; set; } = "";
    public string password_hash { get; set; } = "";
    public string role { get; set; } = "Viewer";
    public int failed_attempts { get; set; }
    public DateTimeOffset? locked_until { get; set; }
    public DateTimeOffset created_at { get; set; }
    public DateTimeOffset? last_login_at { get; set; }
}

internal sealed class CheckRow
{
    public DateTimeOffset checked_at { get; set; }
    public string outcome { get; set; } = "";
    public double? latency_ms { get; set; }
    public string summary { get; set; } = "";
}

internal sealed class LatencyRow
{
    public DateTimeOffset bucket { get; set; }
    public double? avg_ms { get; set; }
    public double? max_ms { get; set; }
    public int checks { get; set; }
    public int failures { get; set; }
}
#pragma warning restore IDE1006
