namespace CosmosMonitor.Application.Import;

/// <summary>
/// Credenciales para leer MonitoreoSIS. Se usan solo durante la operación y NUNCA se guardan.
/// </summary>
/// <param name="ApiBaseUrl">Ej. http://servidor:8083</param>
public sealed record MonitoreoSisCredentials(string ApiBaseUrl, string Username, string Password)
{
    // Evita que la contraseña aparezca si el objeto llega a un log.
    public override string ToString() => $"MonitoreoSisCredentials {{ ApiBaseUrl = {ApiBaseUrl}, Username = {Username}, Password = *** }}";
}

public sealed record ExternalServer(string Name, string Address, string? Description, bool IsActive);

/// <summary>Sitio IIS o app web del otro monitor.</summary>
public sealed record ExternalSite(
    string Name,
    string Url,
    string? ServerName,
    string? SiteType,
    string? HealthCheckPath,
    string? ExpectedContent,
    int? ExpectedStatusCode,
    bool IsActive,
    bool IsPublicWebApp);

/// <summary>
/// Instancia SQL. De la cadena de conexión solo se conserva el servidor y el puerto: la contraseña se descarta.
/// </summary>
public sealed record ExternalSqlInstance(string Name, string Host, int? Port, string? InstanceName, string? Description, bool IsActive);

/// <summary>Estado de un recurso según el otro monitor.</summary>
public sealed record ExternalStatus(string Name, string Kind, bool IsOnline, bool HasBeenChecked, string? StatusText);

public sealed record ExternalInventory(
    IReadOnlyList<ExternalServer> Servers,
    IReadOnlyList<ExternalSite> Sites,
    IReadOnlyList<ExternalSqlInstance> SqlInstances);

/// <summary>Cliente de SOLO LECTURA del otro monitor (login + consultas GET).</summary>
public interface IMonitoreoSisClient
{
    Task<ExternalInventory> FetchInventoryAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken);
    Task<IReadOnlyList<ExternalStatus>> FetchStatusAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken);
}

// ---- Resultados para pantalla ----

/// <param name="Key">Identificador estable del elemento (para excluirlo de la importación).</param>
/// <param name="Action">"New" (se importará), "Duplicate" (ya existe) o "Skip" (se omite por defecto).</param>
public sealed record ImportItemDto(
    string Key,
    string Kind,
    string Name,
    string Host,
    string? ParentName,
    IReadOnlyList<string> Probes,
    string Action,
    string? Note);

public sealed record ImportPreviewDto(IReadOnlyList<ImportItemDto> Items, int ToCreate, int Duplicates, int Skipped);

public sealed record ImportResultDto(int Created, int Skipped, IReadOnlyList<string> Errors);

/// <param name="Agree">Si ambos monitores dicen lo mismo.</param>
public sealed record ComparisonRowDto(
    string Name,
    string Kind,
    string MonitoreoSis,
    string? MonitoreoSisDetail,
    string Cosmos,
    string? CosmosDiagnosis,
    bool Agree,
    string? Verdict);

public sealed record ComparisonReportDto(DateTimeOffset GeneratedAt, int Total, int Agree, int Disagree, IReadOnlyList<ComparisonRowDto> Rows);
