using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.Application.Resources;

/// <summary>
/// Casos de uso del inventario: crear, editar, borrar y configurar la campana.
/// Las reglas de validación viven en el dominio; aquí solo se traducen a mensajes para el formulario.
/// </summary>
public sealed class ResourceService(IResourceRepository repository, IMonitorScheduler scheduler, ICloudAccessPolicy cloud)
{
    public async Task<ResourceCommandResult> CreateAsync(ResourceInput input, CancellationToken cancellationToken)
    {
        if (!TryBuild(0, input, out var resource, out var errors))
            return ResourceCommandResult.Invalid(errors);

        var relationError = await ValidateRelationsAsync(resource!, cancellationToken);
        if (relationError is not null)
            return ResourceCommandResult.Invalid(relationError);

        var id = await repository.AddAsync(resource!, cancellationToken);
        scheduler.NotifyResourcesChanged();
        return ResourceCommandResult.Ok(id);
    }

    /// <summary>Devuelve null si el recurso no existe.</summary>
    public async Task<ResourceCommandResult?> UpdateAsync(int id, ResourceInput input, CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(id, cancellationToken);
        if (existing is null)
            return null;

        if (!TryBuild(id, input, out var resource, out var errors))
            return ResourceCommandResult.Invalid(errors);

        var relationError = await ValidateRelationsAsync(resource!, cancellationToken);
        if (relationError is not null)
            return ResourceCommandResult.Invalid(relationError);

        // Un servidor con sitios alojados no puede convertirse en otra cosa.
        if (existing.Kind == ResourceKind.Server && resource!.Kind != ResourceKind.Server)
        {
            var all = await repository.GetAllAsync(cancellationToken);
            if (all.Any(r => r.ParentId == id))
                return ResourceCommandResult.Invalid("Este servidor tiene sitios o bases alojados; quítalos antes de cambiarle el tipo.");
        }

        if (!await repository.UpdateAsync(resource!, cancellationToken))
            return null;

        scheduler.NotifyResourcesChanged();
        return ResourceCommandResult.Ok(id);
    }

    /// <summary>Cambia solo la campana (prioridad, activa, silencio, nota). Null si no existe.</summary>
    public async Task<ResourceCommandResult?> UpdateAlertingAsync(int id, AlertingInput input, CancellationToken cancellationToken)
    {
        var existing = await repository.GetByIdAsync(id, cancellationToken);
        if (existing is null)
            return null;

        if (!TryBuildAlerting(input, out var alerting, out var error))
            return ResourceCommandResult.Invalid(error!);

        var updated = new Resource(existing.Id, existing.Name, existing.Host, existing.Kind, existing.Probes, existing.Group, existing.IsActive,
            existing.ParentId, alerting, existing.DependsOnId);
        await repository.UpdateAsync(updated, cancellationToken);
        scheduler.NotifyResourcesChanged();
        return ResourceCommandResult.Ok(id);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var deleted = await repository.DeleteAsync(id, cancellationToken);
        if (deleted)
            scheduler.NotifyResourcesChanged();
        return deleted;
    }

    /// <summary>Servidor padre, dependencia y permiso de nube.</summary>
    private async Task<string?> ValidateRelationsAsync(Resource resource, CancellationToken cancellationToken)
    {
        // Permiso pendiente: un recurso en la nube sin autorización solo puede guardarse en pausa.
        if (resource.IsActive && cloud.BlockedHostsOf(resource) is [var blocked, ..])
            return CloudTargets.PendingPermissionMessage(blocked);

        if (resource.ParentId is { } parentId)
        {
            var parent = await repository.GetByIdAsync(parentId, cancellationToken);
            if (parent is null)
                return "El servidor indicado no existe.";
            if (parent.Kind != ResourceKind.Server)
                return "Solo se puede asociar a un recurso de tipo Servidor.";
        }

        if (resource.DependsOnId is { } depId)
        {
            var dependency = await repository.GetByIdAsync(depId, cancellationToken);
            if (dependency is null)
                return "La dependencia indicada no existe.";
            if (dependency.DependsOnId == resource.Id && resource.Id != 0)
                return "Dependencia circular: ese recurso ya depende de este.";
        }

        return null;
    }

    /// <summary>Construye el recurso de dominio; si algo no es válido, devuelve los mensajes.</summary>
    public static bool TryBuild(int id, ResourceInput input, out Resource? resource, out string[] errors)
    {
        resource = null;
        var problems = new List<string>();

        if (!Enum.TryParse<ResourceKind>(input.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
            problems.Add($"Tipo de recurso no válido: '{input.Kind}'.");

        var probes = new List<ProbeDefinition>();
        foreach (var (probe, index) in (input.Probes ?? []).Select((p, i) => (p, i + 1)))
        {
            try
            {
                probes.Add(BuildProbe(probe));
            }
            catch (ArgumentException ex)
            {
                problems.Add($"Prueba {index}: {CleanMessage(ex)}");
            }
        }

        if (!TryBuildAlerting(input.Alerting ?? new AlertingInput(), out var alerting, out var alertingError))
            problems.Add(alertingError!);

        if (problems.Count == 0)
        {
            try
            {
                resource = new Resource(id, input.Name, input.Host, kind, probes, input.Group, input.IsActive, input.ParentId, alerting, input.DependsOnId);
            }
            catch (ArgumentException ex)
            {
                problems.Add(CleanMessage(ex));
            }
        }

        errors = [.. problems];
        return problems.Count == 0;
    }

    private static bool TryBuildAlerting(AlertingInput input, out ResourceAlerting? alerting, out string? error)
    {
        alerting = null;
        error = null;

        if (!Enum.TryParse<AlertPriority>(input.Priority, ignoreCase: true, out var priority) || !Enum.IsDefined(priority))
        {
            error = $"Prioridad no válida: '{input.Priority}'. Use Low, Medium, High o Critical.";
            return false;
        }

        try
        {
            alerting = new ResourceAlerting(priority, input.BellEnabled, input.MutedUntil?.ToUniversalTime(), input.OnCallNote).Validated();
            return true;
        }
        catch (ArgumentException ex)
        {
            error = CleanMessage(ex);
            return false;
        }
    }

    private static ProbeDefinition BuildProbe(ProbeInput input)
    {
        // Se filtra antes de TimeSpan.FromSeconds, que lanza OverflowException con valores enormes.
        if (input.TimeoutSeconds is { } raw && (!double.IsFinite(raw) || raw <= 0 || raw > 3600))
            throw new ArgumentException("el timeout no es válido.");

        var timeout = input.TimeoutSeconds is { } s ? TimeSpan.FromSeconds(s) : (TimeSpan?)null;

        if (!Enum.TryParse<ProbeKind>(input.Kind, ignoreCase: true, out var kind) || !Enum.IsDefined(kind))
            throw new ArgumentException($"tipo de prueba no válido: '{input.Kind}'.");

        return kind switch
        {
            ProbeKind.Icmp => ProbeDefinition.Icmp(timeout, input.IsCritical ?? false),
            ProbeKind.Tcp => ProbeDefinition.Tcp(input.Port ?? throw new ArgumentException("el puerto es obligatorio."), timeout, input.IsCritical ?? false),
            ProbeKind.Http => ProbeDefinition.Http(
                Uri.TryCreate(input.Url, UriKind.Absolute, out var url) ? url : throw new ArgumentException("la URL no es válida."),
                input.ExpectedStatusCode ?? 200,
                timeout,
                input.IsCritical ?? true,
                input.ExpectedContent),
            _ => throw new ArgumentException($"tipo de prueba no válido: '{input.Kind}'."),
        };
    }

    // ArgumentException agrega " (Parameter 'x')" al mensaje; para el usuario sobra.
    private static string CleanMessage(ArgumentException ex)
    {
        var message = ex.Message;
        var cut = message.IndexOf(" (Parameter", StringComparison.Ordinal);
        if (cut < 0)
            cut = message.IndexOf(" (Parámetro", StringComparison.Ordinal);
        return cut > 0 ? message[..cut] : message;
    }
}
