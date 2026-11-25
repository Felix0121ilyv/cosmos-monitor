using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.Application.Abstractions;

/// <summary>
/// Permiso para contactar servicios en la nube. Por defecto NO hay ninguno autorizado.
/// La implementación lee la lista CosmosMonitor:AllowedCloudHosts de la configuración.
/// </summary>
public interface ICloudAccessPolicy
{
    bool IsAllowed(string host);
}

public static class CloudAccessPolicyExtensions
{
    /// <summary>Destinos en la nube de este recurso que NO tienen permiso (vacío = se puede contactar).</summary>
    public static IReadOnlyList<string> BlockedHostsOf(this ICloudAccessPolicy policy, Resource resource) =>
        CloudTargets.CloudHostsOf(resource).Where(h => !policy.IsAllowed(h)).ToList();

    public static bool IsBlocked(this ICloudAccessPolicy policy, Resource resource) =>
        policy.BlockedHostsOf(resource).Count > 0;
}
