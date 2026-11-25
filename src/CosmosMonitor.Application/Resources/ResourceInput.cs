namespace CosmosMonitor.Application.Resources;

/// <summary>Datos de una prueba tal como llegan del formulario.</summary>
/// <param name="Kind">"Icmp", "Tcp" o "Http".</param>
public sealed record ProbeInput(
    string Kind,
    int? Port = null,
    string? Url = null,
    int? ExpectedStatusCode = null,
    bool? IsCritical = null,
    double? TimeoutSeconds = null,
    string? ExpectedContent = null);

/// <summary>Configuración de la campana tal como llega del formulario.</summary>
/// <param name="Priority">"Low", "Medium", "High" o "Critical".</param>
public sealed record AlertingInput(
    string Priority = "Medium",
    bool BellEnabled = false,
    DateTimeOffset? MutedUntil = null,
    string? OnCallNote = null);

/// <summary>Datos de un recurso tal como llegan del formulario.</summary>
/// <param name="Kind">"Server", "Website" o "Database".</param>
/// <param name="ParentId">Servidor que aloja este sitio o base (opcional).</param>
/// <param name="DependsOnId">Recurso del que depende para funcionar, ej. su base de datos (opcional).</param>
public sealed record ResourceInput(
    string Name,
    string Host,
    string Kind,
    string? Group,
    bool IsActive,
    IReadOnlyList<ProbeInput> Probes,
    int? ParentId = null,
    AlertingInput? Alerting = null,
    int? DependsOnId = null);

/// <summary>Resultado de crear o editar: el Id o la lista de errores para mostrar en el formulario.</summary>
public sealed record ResourceCommandResult(int? Id, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Errors.Count == 0;

    public static ResourceCommandResult Ok(int id) => new(id, []);
    public static ResourceCommandResult Invalid(params string[] errors) => new(null, errors);
}
