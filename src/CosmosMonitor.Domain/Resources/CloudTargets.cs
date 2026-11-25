namespace CosmosMonitor.Domain.Resources;

/// <summary>
/// Servicios en la nube pública (Azure, Amazon, Google).
///
/// Regla (orden del usuario, 19-nov-2026): Cosmos Monitor NO contacta la nube sin permiso explícito.
/// Un recurso en la nube puede existir en el inventario, pero en pausa ("permiso pendiente"), y solo se puede
/// activar si su nombre está en la lista de autorizados de la configuración (CosmosMonitor:AllowedCloudHosts).
/// </summary>
public static class CloudTargets
{
    private static readonly string[] Suffixes =
    [
        // Microsoft Azure
        ".windows.net",          // SQL, Storage, Service Bus…
        ".azure.com",
        ".azure.net",
        ".azurewebsites.net",
        ".azure-api.net",
        ".azurecr.io",
        ".azureedge.net",
        ".azurefd.net",
        ".cloudapp.net",
        ".cloudapp.azure.com",
        ".trafficmanager.net",
        ".microsoftonline.com",
        // Otras nubes públicas
        ".amazonaws.com",
        ".cloudfront.net",
        ".googleapis.com",
        ".appspot.com",
        ".run.app",
    ];

    public static bool IsCloud(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;

        var h = Normalize(host);
        return Suffixes.Any(s => h.EndsWith(s, StringComparison.Ordinal) || h == s.TrimStart('.'));
    }

    /// <summary>Todos los destinos en la nube que contactaría el recurso (su host y los de sus URLs).</summary>
    public static IReadOnlyList<string> CloudHostsOf(Resource resource) =>
        new[] { resource.Host }
            .Concat(resource.Probes.Where(p => p.Url is not null).Select(p => p.Url!.Host))
            .Where(IsCloud)
            .Select(Normalize)
            .Distinct()
            .ToList();

    public static string Normalize(string host) => host.Trim().TrimEnd('.').ToLowerInvariant();

    public static string PendingPermissionMessage(string host) =>
        $"'{host}' es un servicio en la nube y no hay permiso para contactarlo. Se guarda en pausa (permiso pendiente); " +
        "para activarlo, primero hay que agregarlo a CosmosMonitor:AllowedCloudHosts.";
}
