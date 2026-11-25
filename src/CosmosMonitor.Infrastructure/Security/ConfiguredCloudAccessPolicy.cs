using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure.Security;

/// <summary>
/// Permiso de nube según CosmosMonitor:AllowedCloudHosts. Solo autoriza nombres EXACTOS
/// (autorizar "miservidor.database.windows.net" no autoriza ningún otro servidor de Azure).
/// </summary>
public sealed class ConfiguredCloudAccessPolicy(IOptionsMonitor<CosmosMonitorOptions> options) : ICloudAccessPolicy
{
    public bool IsAllowed(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;

        var normalized = CloudTargets.Normalize(host);
        return options.CurrentValue.AllowedCloudHosts.Any(a => !string.IsNullOrWhiteSpace(a) && CloudTargets.Normalize(a) == normalized);
    }
}
