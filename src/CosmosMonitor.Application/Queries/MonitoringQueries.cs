using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.Application.Queries;

/// <summary>
/// Consultas para pantallas: toma los datos del read model y les agrega el diagnóstico por capas
/// (que necesita ver al servidor junto con sus sitios y bases).
/// </summary>
public sealed class MonitoringQueries(IMonitoringReadModel read, MonitorPolicy policy, ICloudAccessPolicy cloud)
{
    public async Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken)
    {
        var dashboard = await read.GetDashboardAsync(cancellationToken);
        return dashboard with { Resources = WithDiagnosis(dashboard.Resources) };
    }

    public async Task<ResourceStatusDto?> GetResourceStatusAsync(int resourceId, CancellationToken cancellationToken)
    {
        var dashboard = await GetDashboardAsync(cancellationToken);
        return dashboard.Resources.FirstOrDefault(r => r.Id == resourceId);
    }

    public async Task<ResourceDetailDto?> GetResourceDetailAsync(int resourceId, CancellationToken cancellationToken)
    {
        var detail = await read.GetResourceDetailAsync(resourceId, cancellationToken);
        if (detail is null)
            return null;

        var all = (await GetDashboardAsync(cancellationToken)).Resources;
        var self = all.FirstOrDefault(r => r.Id == resourceId) ?? detail.Resource;
        var children = all.Where(r => r.ParentId == resourceId).ToList();

        return detail with { Resource = self, Children = children };
    }

    /// <summary>Calcula el diagnóstico de cada recurso viendo a todos los demás (servidor ↔ sitios).</summary>
    public IReadOnlyList<ResourceStatusDto> WithDiagnosis(IReadOnlyList<ResourceStatusDto> resources)
    {
        // "Permiso pendiente": en pausa y con algún destino en la nube sin autorización.
        var marked = resources.Select(r => r with { PendingPermission = !r.IsActive && HasBlockedCloudTarget(r) }).ToList();
        var snapshots = marked.Select(ToSnapshot).ToList();
        var byId = snapshots.ToDictionary(s => s.Id);

        return marked
            .Select(r => r with { Diagnosis = ToDto(DiagnosisBuilder.Build(byId[r.Id], snapshots, policy.SlowThreshold)) })
            .ToList();
    }

    private bool HasBlockedCloudTarget(ResourceStatusDto r) =>
        new[] { r.Host }
            .Concat(r.Probes.Where(p => p.Url is not null).Select(p => Uri.TryCreate(p.Url, UriKind.Absolute, out var u) ? u.Host : ""))
            .Any(h => CloudTargets.IsCloud(h) && !cloud.IsAllowed(h));

    public static ResourceSnapshot ToSnapshot(ResourceStatusDto r) => new(
        r.Id,
        r.Name,
        Enum.TryParse<ResourceKind>(r.Kind, out var kind) ? kind : ResourceKind.Server,
        r.ParentId,
        r.IsActive,
        Enum.TryParse<HealthStatus>(r.Status, out var status) ? status : HealthStatus.Pending,
        r.LastLatencyMs,
        r.LastProbes.Select(p => new ProbeOutcome(
            Enum.TryParse<ProbeKind>(p.Kind, out var pk) ? pk : ProbeKind.Tcp,
            p.Label,
            p.Success,
            Enum.TryParse<FailureKind>(p.Failure, out var fk) ? fk : FailureKind.Other,
            p.Detail,
            p.LatencyMs,
            p.HttpStatusCode)).ToList(),
        r.DependsOnId,
        r.PendingPermission);

    public static DiagnosisDto ToDto(Diagnosis d) =>
        new(d.Level.ToString(), d.Headline, d.Happened, d.NotHappened, d.LikelyCause);
}
