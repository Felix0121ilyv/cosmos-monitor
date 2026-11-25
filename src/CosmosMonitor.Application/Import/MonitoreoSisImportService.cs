using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Application.Import;

/// <summary>
/// Importa el inventario de MonitoreoSIS y compara su estado con el de Cosmos Monitor.
///
///  - Solo LEE MonitoreoSIS (login + GET). No cambia nada allá.
///  - No guarda credenciales ni contraseñas: de las bases SQL solo toma servidor y puerto.
///  - Todo entra en modo observación: campana apagada, prioridad Media.
///  - Servidores: Ping + RDP (3389). Sitios: HTTP. Bases: conexión TCP al puerto de SQL Server.
/// </summary>
public sealed class MonitoreoSisImportService(
    IMonitoreoSisClient client,
    IResourceRepository repository,
    IMonitorScheduler scheduler,
    MonitoringQueries queries,
    ICloudAccessPolicy cloud,
    TimeProvider clock,
    ILogger<MonitoreoSisImportService> logger)
{
    private const int RdpPort = 3389;
    private const int SqlDefaultPort = 1433;

    /// <summary>Elemento planificado: lo que se mostrará en la vista previa y, si se confirma, se creará.</summary>
    private sealed record PlannedItem(ImportItemDto Dto, Resource? Resource, string? ParentKey);

    public async Task<ImportPreviewDto> PreviewAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        var plan = await PlanAsync(credentials, cancellationToken);
        var items = plan.Select(p => p.Dto).ToList();
        return new ImportPreviewDto(items, items.Count(i => i.Action == "New"), items.Count(i => i.Action == "Duplicate"), items.Count(i => i.Action == "Skip"));
    }

    public async Task<ImportResultDto> CommitAsync(MonitoreoSisCredentials credentials, IReadOnlyCollection<string>? excludeKeys, CancellationToken cancellationToken)
    {
        var exclude = new HashSet<string>(excludeKeys ?? [], StringComparer.OrdinalIgnoreCase);
        var plan = await PlanAsync(credentials, cancellationToken);
        var existing = await repository.GetAllAsync(cancellationToken);

        // Clave del servidor → Id en Cosmos (los ya existentes también sirven para enlazar los sitios).
        var serverIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in plan.Where(p => p.Dto.Kind == nameof(ResourceKind.Server) && p.Dto.Action == "Duplicate"))
        {
            var match = existing.FirstOrDefault(r => r.Kind == ResourceKind.Server &&
                (r.Name.Equals(item.Dto.Name, StringComparison.OrdinalIgnoreCase) || r.Host.Equals(item.Dto.Host, StringComparison.OrdinalIgnoreCase)));
            if (match is not null)
                serverIds[item.Dto.Key] = match.Id;
        }

        var created = 0;
        var skipped = 0;
        var errors = new List<string>();

        // Primero los servidores, luego sitios y bases (que necesitan el Id del servidor).
        foreach (var item in plan.OrderBy(p => p.Dto.Kind == nameof(ResourceKind.Server) ? 0 : 1))
        {
            if (item.Dto.Action != "New" || item.Resource is null || exclude.Contains(item.Dto.Key))
            {
                skipped++;
                continue;
            }

            try
            {
                var r = item.Resource;
                int? parentId = item.ParentKey is not null && serverIds.TryGetValue(item.ParentKey, out var pid) ? pid : null;
                var toSave = new Resource(0, r.Name, r.Host, r.Kind, r.Probes, r.Group, r.IsActive, parentId, r.Alerting, r.DependsOnId);
                var id = await repository.AddAsync(toSave, cancellationToken);

                if (r.Kind == ResourceKind.Server)
                    serverIds[item.Dto.Key] = id;
                created++;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                errors.Add($"{item.Dto.Name}: {ex.Message}");
            }
        }

        if (created > 0)
            scheduler.NotifyResourcesChanged();

        logger.LogInformation("Importación desde MonitoreoSIS: {Created} creados, {Skipped} omitidos, {Errors} errores.", created, skipped, errors.Count);
        return new ImportResultDto(created, skipped, errors);
    }

    /// <summary>Compara lo que dice MonitoreoSIS con lo que dice Cosmos, recurso por recurso.</summary>
    public async Task<ComparisonReportDto> CompareAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        var external = await client.FetchStatusAsync(credentials, cancellationToken);
        var cosmos = (await queries.GetDashboardAsync(cancellationToken)).Resources;
        var rows = new List<ComparisonRowDto>();

        foreach (var ext in external)
        {
            var mine = cosmos.FirstOrDefault(c => c.Name.Equals(ext.Name, StringComparison.OrdinalIgnoreCase))
                       ?? (ext.Kind == nameof(ResourceKind.Database)
                           ? cosmos.FirstOrDefault(c => c.Kind == nameof(ResourceKind.Database) &&
                               (c.Name.Contains($"({ext.Name}", StringComparison.OrdinalIgnoreCase) || c.Name.Contains($", {ext.Name}", StringComparison.OrdinalIgnoreCase)))
                           : null);

            var sis = !ext.HasBeenChecked ? "Sin verificar" : ext.IsOnline ? "En línea" : "Caído";

            if (mine is null)
            {
                rows.Add(new(ext.Name, ext.Kind, sis, ext.StatusText, "No importado", null, false, "No existe en el Monitor de servidores."));
                continue;
            }

            var cosmosState = mine.Status switch
            {
                "Up" => "En línea",
                "Slow" => "Lento",
                "Down" => "Caído",
                "Suspect" or "Recovering" => "Verificando",
                "Paused" => "En pausa",
                _ => "Sin verificar",
            };

            var sisUp = sis == "En línea";
            var cosmosUp = cosmosState is "En línea" or "Lento";
            var sisDown = sis == "Caído";
            var cosmosDown = cosmosState == "Caído";

            var (agree, verdict) = (sisDown, cosmosDown, sisUp, cosmosUp) switch
            {
                (true, false, _, true) => (false, "Falso positivo de MonitoreoSIS: el recurso está activo. " + mine.Diagnosis?.Headline),
                (false, true, true, _) => (false, "Este monitor detecta una caída que MonitoreoSIS no ve."),
                (true, true, _, _) => (true, "Ambos coinciden: caído."),
                (_, _, true, true) => (true, "Ambos coinciden: en línea."),
                _ => (false, "Sin datos suficientes para comparar todavía."),
            };

            rows.Add(new(ext.Name, ext.Kind, sis, ext.StatusText, cosmosState, mine.Diagnosis?.Headline, agree, verdict));
        }

        return new ComparisonReportDto(clock.GetUtcNow(), rows.Count, rows.Count(r => r.Agree), rows.Count(r => !r.Agree), rows);
    }

    // ------------------------------------------------------------------ planificación

    private async Task<List<PlannedItem>> PlanAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        var inventory = await client.FetchInventoryAsync(credentials, cancellationToken);
        var existing = await repository.GetAllAsync(cancellationToken);
        var observation = new ResourceAlerting(AlertPriority.Medium, BellEnabled: false);
        var plan = new List<PlannedItem>();

        // ---- Servidores ----
        var serverKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // nombre o dirección → clave
        foreach (var s in inventory.Servers)
        {
            var key = "srv:" + s.Name.Trim().ToLowerInvariant();
            serverKeys[s.Name.Trim()] = key;
            serverKeys[s.Address.Trim()] = key;

            var probes = new List<ProbeDefinition> { ProbeDefinition.Icmp(), ProbeDefinition.Tcp(RdpPort) };
            var duplicate = existing.Any(r => r.Kind == ResourceKind.Server &&
                (r.Host.Equals(s.Address.Trim(), StringComparison.OrdinalIgnoreCase) || r.Name.Equals(s.Name.Trim(), StringComparison.OrdinalIgnoreCase)));

            plan.Add(Build(key, s.Name, s.Address, ResourceKind.Server, "Servidores", s.IsActive, probes, null, null,
                duplicate ? "Duplicate" : "New", duplicate ? "Ya existe en este monitor." : null, observation));
        }

        // ---- Sitios y apps web ----
        var sitesByUrl = inventory.Sites
            .Select(site => (site, url: BuildSiteUrl(site)))
            .GroupBy(x => x.url?.AbsoluteUri.TrimEnd('/').ToLowerInvariant() ?? "invalid:" + x.site.Name)
            .ToList();

        foreach (var group in sitesByUrl)
        {
            // Si hay varias entradas con la misma URL, se queda la que tiene servidor válido y no se llama "prueba".
            var ordered = group
                .OrderByDescending(x => x.site.ServerName is { } sn && serverKeys.ContainsKey(sn.Trim()))
                .ThenBy(x => x.site.Name.Contains("prueba", StringComparison.OrdinalIgnoreCase))
                .ToList();
            var keeper = ordered[0].site.Name;

            foreach (var (site, url) in ordered)
            {
                var key = "site:" + site.Name.Trim().ToLowerInvariant();
                var groupName = site.IsPublicWebApp ? "Apps web" : "Sitios IIS";
                string? parentKey = site.ServerName is { } sn && serverKeys.TryGetValue(sn.Trim(), out var pk) ? pk : null;
                var parentName = parentKey is null ? null : inventory.Servers.First(s => "srv:" + s.Name.Trim().ToLowerInvariant() == parentKey).Name;

                if (url is null)
                {
                    plan.Add(Build(key, site.Name, site.Url, ResourceKind.Website, groupName, site.IsActive, [], null, parentName, "Skip", "URL no válida.", observation));
                    continue;
                }

                var probe = ProbeDefinition.Http(url,
                    site.ExpectedStatusCode is >= 100 and <= 599 ? site.ExpectedStatusCode.Value : 200,
                    expectedContent: site.ExpectedContent is { Length: > 0 and <= ProbeDefinition.MaxExpectedContentLength } ? site.ExpectedContent : null);

                string action = "New";
                string? note = null;

                if (!site.Name.Equals(keeper, StringComparison.Ordinal))
                {
                    action = "Skip";
                    note = $"Misma URL que '{keeper}' (duplicado en MonitoreoSIS).";
                }
                else if (existing.Any(r => r.Probes.Any(p => p.Kind == ProbeKind.Http && p.Url == url)))
                {
                    action = "Duplicate";
                    note = "Ya existe en este monitor.";
                }
                else if (site.ServerName is { Length: > 0 } serverName && parentKey is null)
                {
                    note = $"El servidor '{serverName}' no existe en MonitoreoSIS; se importa sin servidor.";
                }

                plan.Add(Build(key, site.Name, url.Host, ResourceKind.Website, groupName, site.IsActive, [probe], parentKey, parentName, action, note, observation));
            }
        }

        // ---- Bases de datos: una sola prueba por servidor SQL (varias bases en la misma instancia = misma prueba) ----
        foreach (var instance in inventory.SqlInstances.GroupBy(s => (Host: s.Host.Trim().ToLowerInvariant(), Port: s.Port ?? SqlDefaultPort)))
        {
            var first = instance.First();
            var dbNames = instance.Select(i => i.Name).ToList();
            var port = instance.Key.Port;
            var hostLabel = first.Host.Trim() + (port != SqlDefaultPort ? $":{port}" : "");
            var name = $"SQL Server {hostLabel} ({string.Join(", ", dbNames)})";
            if (name.Length > 150)
                name = $"SQL Server {hostLabel} ({dbNames.Count} bases)";

            var key = $"sql:{instance.Key.Host}:{port}";
            string? parentKey = serverKeys.TryGetValue(first.Host.Trim(), out var pk) ? pk : null;
            var parentName = parentKey is null ? null : inventory.Servers.First(s => "srv:" + s.Name.Trim().ToLowerInvariant() == parentKey).Name;

            var notes = new List<string> { $"Bases en esta instancia: {string.Join(", ", dbNames)}. Solo se prueba la conexión TCP; no se usa usuario ni contraseña." };
            if (instance.Any(i => i.InstanceName is not null) && instance.All(i => i.Port is null))
                notes.Add("Instancia con nombre: se asume el puerto 1433; si usa puerto dinámico habrá que ajustarlo.");

            var duplicate = existing.Any(r => r.Kind == ResourceKind.Database && r.Host.Equals(first.Host.Trim(), StringComparison.OrdinalIgnoreCase) &&
                                              r.Probes.Any(p => p.Kind == ProbeKind.Tcp && p.Port == port));

            plan.Add(Build(key, name, first.Host.Trim(), ResourceKind.Database, "Bases de datos", instance.Any(i => i.IsActive),
                [ProbeDefinition.Tcp(port, isCritical: true)], parentKey, parentName,
                duplicate ? "Duplicate" : "New", string.Join(" ", notes), observation));
        }

        return plan;
    }

    private PlannedItem Build(string key, string name, string host, ResourceKind kind, string group, bool isActive,
        IReadOnlyList<ProbeDefinition> probes, string? parentKey, string? parentName, string action, string? note, ResourceAlerting alerting)
    {
        Resource? resource = null;
        if (probes.Count > 0)
        {
            try
            {
                resource = new Resource(0, name, host, kind, probes, group, isActive, alerting: alerting);

                // Permiso pendiente: lo que está en la nube sin autorización se importa EN PAUSA (visible, pero no se contacta).
                if (cloud.BlockedHostsOf(resource) is [var blocked, ..])
                {
                    resource = new Resource(0, name, host, kind, probes, group, isActive: false, alerting: alerting);
                    note = $"En pausa — permiso pendiente: '{blocked}' está en la nube y no se contactará hasta autorizarlo." +
                           (note is null ? "" : " " + note);
                }
            }
            catch (ArgumentException ex)
            {
                action = "Skip";
                note = ex.Message;
            }
        }

        var dto = new ImportItemDto(key, kind.ToString(), name.Trim(), host.Trim(), parentName, probes.Select(p => p.Describe()).ToList(), action, note);
        return new PlannedItem(dto, resource, parentKey);
    }

    /// <summary>Si el sitio es de tipo HealthCheck/Api y tiene ruta de salud, se prueba esa ruta.</summary>
    private static Uri? BuildSiteUrl(ExternalSite site)
    {
        if (!Uri.TryCreate(site.Url?.Trim(), UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            return null;

        if (site.SiteType is "HealthCheck" or "Api" && !string.IsNullOrWhiteSpace(site.HealthCheckPath))
            return Uri.TryCreate(url, site.HealthCheckPath.Trim(), out var health) ? health : url;

        return url;
    }
}
