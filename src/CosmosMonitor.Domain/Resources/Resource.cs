using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Domain.Resources;

/// <summary>
/// Algo que se vigila: un servidor, un sitio web o una instancia de base de datos.
/// Los sitios y bases pueden pertenecer a un servidor (<see cref="ParentId"/>) para el diagnóstico por capas.
/// </summary>
public sealed class Resource
{
    /// <summary>
    /// Límite de pruebas por recurso. Evita que una configuración se convierta en un escaneo de puertos.
    /// </summary>
    public const int MaxProbes = 8;

    public int Id { get; }
    public string Name { get; }

    /// <summary>IP o nombre DNS. Lo usan las pruebas Ping y TCP.</summary>
    public string Host { get; }

    public ResourceKind Kind { get; }

    /// <summary>Agrupación libre para el dashboard (ej. "Servidores web", "Sede central").</summary>
    public string? Group { get; }

    public bool IsActive { get; }
    public IReadOnlyList<ProbeDefinition> Probes { get; }

    /// <summary>Servidor que aloja este sitio o base (null para servidores o recursos sueltos).</summary>
    public int? ParentId { get; }

    public ResourceAlerting Alerting { get; }

    /// <summary>
    /// Recurso del que depende para funcionar (ej. la app Bitácora depende de su base de datos).
    /// Permite inferir el estado de una dependencia que no se vigila directamente.
    /// </summary>
    public int? DependsOnId { get; }

    public Resource(int id, string name, string host, ResourceKind kind, IEnumerable<ProbeDefinition> probes, string? group = null, bool isActive = true,
        int? parentId = null, ResourceAlerting? alerting = null, int? dependsOnId = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("El nombre es obligatorio.", nameof(name));

        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("El host (IP o nombre) es obligatorio.", nameof(host));

        if (!Enum.IsDefined(kind))
            throw new ArgumentException("Tipo de recurso no válido.", nameof(kind));

        var probeList = probes?.ToList() ?? throw new ArgumentNullException(nameof(probes));

        if (probeList.Count == 0)
            throw new ArgumentException("El recurso necesita al menos una prueba.", nameof(probes));

        if (probeList.Count > MaxProbes)
            throw new ArgumentException($"Máximo {MaxProbes} pruebas por recurso.", nameof(probes));

        // Una misma prueba repetida no aporta nada y duplica la carga sobre el destino.
        if (probeList.Distinct().Count() != probeList.Count)
            throw new ArgumentException("Hay pruebas repetidas.", nameof(probes));

        // Los recursos en la nube SÍ pueden existir (en pausa); el permiso para activarlos lo controla la aplicación.
        // Ver CloudTargets y ResourceService.

        if (dependsOnId is not null && dependsOnId == id && id != 0)
            throw new ArgumentException("Un recurso no puede depender de sí mismo.", nameof(dependsOnId));

        if (parentId is not null && kind == ResourceKind.Server)
            throw new ArgumentException("Un servidor no puede pertenecer a otro servidor.", nameof(parentId));

        if (parentId is not null && parentId == id && id != 0)
            throw new ArgumentException("Un recurso no puede ser su propio servidor.", nameof(parentId));

        Id = id;
        Name = name.Trim();
        Host = host.Trim();
        Kind = kind;
        Group = string.IsNullOrWhiteSpace(group) ? null : group.Trim();
        IsActive = isActive;
        Probes = probeList.AsReadOnly();
        ParentId = parentId;
        Alerting = (alerting ?? ResourceAlerting.Default).Validated();
        DependsOnId = dependsOnId;
    }
}
