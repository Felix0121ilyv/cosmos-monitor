using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CosmosMonitor.Application.Import;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Infrastructure.External;

/// <summary>
/// Cliente de SOLO LECTURA de la API de MonitoreoSIS.
/// Hace exactamente: POST /api/auth/login y GET de servidores, sitios, bases, apps web y dashboard.
/// No tiene ningún método que modifique datos allá. El token vive solo en memoria durante la llamada.
/// </summary>
public sealed class MonitoreoSisClient(IHttpClientFactory httpClientFactory, ILogger<MonitoreoSisClient> logger) : IMonitoreoSisClient
{
    public const string ClientName = "monitoreosis";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<ExternalInventory> FetchInventoryAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        var (client, baseUri) = await LoginAsync(credentials, cancellationToken);

        var servers = await GetAsync<List<ServerJson>>(client, baseUri, "/api/servers", cancellationToken);
        var iis = await GetAsync<List<SiteJson>>(client, baseUri, "/api/iissites", cancellationToken);
        var web = await GetAsync<List<SiteJson>>(client, baseUri, "/api/webapps", cancellationToken);
        var sql = await GetAsync<List<SqlJson>>(client, baseUri, "/api/sqlinstances", cancellationToken);

        var sqlInstances = new List<ExternalSqlInstance>();
        foreach (var s in sql)
        {
            if (TryParseSqlTarget(s.ConnectionString, out var host, out var port, out var instance))
                sqlInstances.Add(new ExternalSqlInstance(s.Name, host, port, instance, s.Description, s.IsActive));
            else
                logger.LogWarning("No se pudo leer el servidor de la instancia SQL {Name}; se omite.", s.Name);
        }

        return new ExternalInventory(
            servers.Select(s => new ExternalServer(s.Name, s.IpAddress, s.Description, s.IsActive)).ToList(),
            iis.Select(s => ToSite(s, isPublicWebApp: false)).Concat(web.Select(s => ToSite(s, isPublicWebApp: true))).ToList(),
            sqlInstances);
    }

    public async Task<IReadOnlyList<ExternalStatus>> FetchStatusAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        var (client, baseUri) = await LoginAsync(credentials, cancellationToken);
        var dashboard = await GetAsync<DashboardJson>(client, baseUri, "/api/dashboard", cancellationToken);

        static IEnumerable<ExternalStatus> Map(IEnumerable<StatusJson>? items, string kind) =>
            (items ?? []).Select(i => new ExternalStatus(i.Name, kind, i.IsOnline, i.HasBeenChecked, i.StatusText));

        return Map(dashboard.Servers, "Server")
            .Concat(Map(dashboard.IisSites, "Website"))
            .Concat(Map(dashboard.WebApps, "Website"))
            .Concat(Map(dashboard.SqlInstances, "Database"))
            .ToList();
    }

    /// <summary>
    /// Extrae SOLO el servidor, el puerto y el nombre de instancia de la cadena de conexión.
    /// Usuario y contraseña se descartan en el acto.
    /// </summary>
    public static bool TryParseSqlTarget(string? connectionString, out string host, out int? port, out string? instance)
    {
        host = "";
        port = null;
        instance = null;

        string dataSource;
        try
        {
            dataSource = new SqlConnectionStringBuilder(connectionString ?? "").DataSource;
        }
        catch (ArgumentException)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(dataSource))
            return false;

        var value = dataSource.Trim();
        var colon = value.IndexOf(':');
        if (colon is > 0 and < 4)
            value = value[(colon + 1)..]; // tcp:, np:, lpc:

        var portSplit = value.Split(',', 2);
        if (portSplit.Length == 2 && int.TryParse(portSplit[1].Trim(), out var p) && p is > 0 and <= 65535)
            port = p;

        var hostSplit = portSplit[0].Split('\\', 2);
        host = hostSplit[0].Trim();
        instance = hostSplit.Length == 2 && hostSplit[1].Trim().Length > 0 ? hostSplit[1].Trim() : null;

        return host.Length > 0 && host != "." && !host.Equals("(local)", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(HttpClient Client, Uri BaseUri)> LoginAsync(MonitoreoSisCredentials credentials, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(credentials.ApiBaseUrl?.Trim().TrimEnd('/'), UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("La URL de la API de MonitoreoSIS no es válida (ej. http://servidor:8083).");

        var client = httpClientFactory.CreateClient(ClientName);
        using var response = await client.PostAsJsonAsync(new Uri(baseUri, "/api/auth/login"),
            new { username = credentials.Username, password = credentials.Password }, Json, cancellationToken);

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            throw new InvalidOperationException("MonitoreoSIS rechazó el usuario o la contraseña.");
        response.EnsureSuccessStatusCode();

        var login = await response.Content.ReadFromJsonAsync<LoginJson>(Json, cancellationToken)
                    ?? throw new InvalidOperationException("MonitoreoSIS no devolvió un token.");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return (client, baseUri);
    }

    private static async Task<T> GetAsync<T>(HttpClient client, Uri baseUri, string path, CancellationToken cancellationToken) where T : new()
    {
        using var response = await client.GetAsync(new Uri(baseUri, path), cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? new T();
    }

    private static ExternalSite ToSite(SiteJson s, bool isPublicWebApp) =>
        new(s.Name, s.Url, s.ServerName, s.SiteType, s.HealthCheckPath, s.ExpectedContent, s.ExpectedStatusCode, s.IsActive, isPublicWebApp);

    // ---- Formas JSON de MonitoreoSIS (solo los campos que se usan; las contraseñas no se mapean) ----

    private sealed record LoginJson(string Token, string? Username, string? Role);
    private sealed record ServerJson(string Name, string IpAddress, string? Description, bool IsActive);
    private sealed record SiteJson(string Name, string Url, string? ServerName, string? SiteType, string? HealthCheckPath, string? ExpectedContent, int? ExpectedStatusCode, bool IsActive);
    private sealed record SqlJson(string Name, string? ConnectionString, string? Description, bool IsActive);
    private sealed record StatusJson(string Name, bool IsOnline, bool HasBeenChecked, string? StatusText);

    private sealed class DashboardJson
    {
        public List<StatusJson>? Servers { get; set; }
        public List<StatusJson>? IisSites { get; set; }
        public List<StatusJson>? SqlInstances { get; set; }
        public List<StatusJson>? WebApps { get; set; }
    }
}
