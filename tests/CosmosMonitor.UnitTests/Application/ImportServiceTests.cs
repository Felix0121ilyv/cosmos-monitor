using System.Text.Json;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Import;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging.Abstractions;

namespace CosmosMonitor.UnitTests.Application;

/// <summary>Importación desde MonitoreoSIS con datos que imitan su inventario real.</summary>
public class ImportServiceTests
{
    private static readonly MonitoreoSisCredentials Credentials = new("http://sis.local:8083", "admin", "Secreta-123");

    private static ExternalInventory Inventory() => new(
        Servers:
        [
            new("SRV-APP-01", "10.0.0.64", null, true),
            new("srv-web-02", "srv-web-02", null, true),
        ],
        Sites:
        [
            new("PRUEBA", "https://visitante.local:4044/", "ASD", "Frontend", null, null, null, true, false),
            new("Visitante", "https://visitante.local:4044/", "SRV-APP-01", "Frontend", null, null, null, true, false),
            new("Compras", "https://compras.local/Account/Login.aspx", "srv-web-02", "Generic", null, "Iniciar", null, true, false),
            new("Huérfano", "https://huerfano.local/", "NO-EXISTE", "Generic", null, null, null, true, false),
            new("Portal", "https://portal.publico/", null, "Generic", null, null, 200, true, true),
        ],
        SqlInstances:
        [
            new("produccion", "SRV-APP-01", null, null, null, true),
            new("bitacora", "SRV-APP-01", null, null, null, true),
            new("zkaccess", "10.0.0.99", 1500, null, null, true),
            new("nube", "miservidor.database.windows.net", null, null, null, true),
        ]);

    [Fact]
    public async Task Las_bases_en_Azure_se_importan_en_pausa_con_permiso_pendiente()
    {
        var (service, repo) = Create();

        var preview = await service.PreviewAsync(Credentials, CancellationToken.None);
        var azure = preview.Items.Single(i => i.Host.EndsWith(".windows.net"));
        await service.CommitAsync(Credentials, null, CancellationToken.None);

        Assert.Contains("permiso pendiente", azure.Note);
        var saved = repo.Items.Single(r => r.Host.EndsWith(".windows.net"));
        Assert.False(saved.IsActive); // visible en el inventario, pero NO se contacta
    }

    [Fact]
    public async Task Con_permiso_explicito_la_base_en_Azure_se_importa_activa()
    {
        var (service, repo) = Create(new AllowList("miservidor.database.windows.net"));

        await service.CommitAsync(Credentials, null, CancellationToken.None);

        Assert.True(repo.Items.Single(r => r.Host.EndsWith(".windows.net")).IsActive);
    }

    private static (MonitoreoSisImportService Service, InMemoryResources Repo) Create(ICloudAccessPolicy? cloud = null)
    {
        cloud ??= new AllowList();
        var repo = new InMemoryResources();
        var service = new MonitoreoSisImportService(
            new FakeSisClient(Inventory()), repo, new NoopScheduler(),
            new MonitoringQueries(new UnusedReadModel(), MonitorPolicy.Default, cloud),
            cloud, TimeProvider.System, NullLogger<MonitoreoSisImportService>.Instance);
        return (service, repo);
    }

    /// <summary>Lista de nubes autorizadas para pruebas (vacía = ninguna).</summary>
    internal sealed class AllowList(params string[] hosts) : ICloudAccessPolicy
    {
        public bool IsAllowed(string host) => hosts.Contains(host.Trim().ToLowerInvariant());
    }

    [Fact]
    public async Task Vista_previa_arma_servidores_sitios_y_bases_correctamente()
    {
        var (service, _) = Create();

        var preview = await service.PreviewAsync(Credentials, CancellationToken.None);
        var byName = preview.Items.ToDictionary(i => i.Name);

        // Servidores: Ping + RDP.
        Assert.Equal(["Ping", "RDP (3389)"], byName["SRV-APP-01"].Probes);

        // Duplicado: se queda "Visitante" (servidor válido) y se omite "PRUEBA".
        Assert.Equal("New", byName["Visitante"].Action);
        Assert.Equal("SRV-APP-01", byName["Visitante"].ParentName);
        Assert.Equal("Skip", byName["PRUEBA"].Action);
        Assert.Contains("Visitante", byName["PRUEBA"].Note);

        // Sitio con servidor inexistente: se importa sin servidor y con nota.
        Assert.Null(byName["Huérfano"].ParentName);
        Assert.Contains("NO-EXISTE", byName["Huérfano"].Note);

        // Bases: las dos de SRV-APP-01 se agrupan en una sola prueba; la otra queda aparte con su puerto.
        var sql64 = preview.Items.Single(i => i.Kind == "Database" && i.Host == "SRV-APP-01");
        Assert.Contains("produccion", sql64.Name);
        Assert.Contains("bitacora", sql64.Name);
        Assert.Equal("SRV-APP-01", sql64.ParentName);
        Assert.Equal(["SQL Server (1433)"], sql64.Probes);
        Assert.Contains(preview.Items, i => i.Kind == "Database" && i.Probes.Contains("TCP 1500"));
    }

    [Fact]
    public async Task La_vista_previa_no_contiene_la_contrasena()
    {
        var (service, _) = Create();

        var json = JsonSerializer.Serialize(await service.PreviewAsync(Credentials, CancellationToken.None));

        Assert.DoesNotContain("Secreta-123", json);
        Assert.DoesNotContain("Secreta-123", Credentials.ToString()); // ToString enmascara la contraseña
        Assert.Contains("***", Credentials.ToString());
    }

    [Fact]
    public async Task Importar_crea_todo_en_modo_observacion_y_enlaza_sitios_con_su_servidor()
    {
        var (service, repo) = Create();

        var result = await service.CommitAsync(Credentials, excludeKeys: null, CancellationToken.None);

        Assert.Empty(result.Errors);
        Assert.All(repo.Items, r => Assert.False(r.Alerting.BellEnabled));

        var appServer = repo.Items.Single(r => r.Name == "SRV-APP-01");
        var visitante = repo.Items.Single(r => r.Name == "Visitante");
        var compras = repo.Items.Single(r => r.Name == "Compras");
        var webServer = repo.Items.Single(r => r.Name == "srv-web-02");

        Assert.Equal(appServer.Id, visitante.ParentId);
        Assert.Equal(webServer.Id, compras.ParentId);
        Assert.Equal("Iniciar", compras.Probes.Single().ExpectedContent);
        Assert.DoesNotContain(repo.Items, r => r.Name == "PRUEBA");
    }

    [Fact]
    public async Task Importar_dos_veces_no_duplica()
    {
        var (service, repo) = Create();
        await service.CommitAsync(Credentials, null, CancellationToken.None);
        var count = repo.Items.Count;

        var second = await service.CommitAsync(Credentials, null, CancellationToken.None);

        Assert.Equal(0, second.Created);
        Assert.Equal(count, repo.Items.Count);
    }

    [Fact]
    public async Task Se_pueden_excluir_elementos()
    {
        var (service, repo) = Create();

        await service.CommitAsync(Credentials, ["site:compras"], CancellationToken.None);

        Assert.DoesNotContain(repo.Items, r => r.Name == "Compras");
    }

    // ---------------------------------------------------------------- dobles de prueba

    private sealed class FakeSisClient(ExternalInventory inventory) : IMonitoreoSisClient
    {
        public Task<ExternalInventory> FetchInventoryAsync(MonitoreoSisCredentials c, CancellationToken ct) => Task.FromResult(inventory);
        public Task<IReadOnlyList<ExternalStatus>> FetchStatusAsync(MonitoreoSisCredentials c, CancellationToken ct) => Task.FromResult<IReadOnlyList<ExternalStatus>>([]);
    }

    internal sealed class InMemoryResources : IResourceRepository
    {
        public List<Resource> Items { get; } = [];

        public Task<IReadOnlyList<Resource>> GetAllAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<Resource>>(Items.ToList());
        public Task<Resource?> GetByIdAsync(int id, CancellationToken ct) => Task.FromResult(Items.FirstOrDefault(r => r.Id == id));

        public Task<int> AddAsync(Resource r, CancellationToken ct)
        {
            var id = Items.Count + 1;
            Items.Add(new Resource(id, r.Name, r.Host, r.Kind, r.Probes, r.Group, r.IsActive, r.ParentId, r.Alerting, r.DependsOnId));
            return Task.FromResult(id);
        }

        public Task<bool> UpdateAsync(Resource r, CancellationToken ct)
        {
            var i = Items.FindIndex(x => x.Id == r.Id);
            if (i < 0) return Task.FromResult(false);
            Items[i] = r;
            return Task.FromResult(true);
        }

        public Task<bool> DeleteAsync(int id, CancellationToken ct) => Task.FromResult(Items.RemoveAll(r => r.Id == id) > 0);
    }

    internal sealed class NoopScheduler : IMonitorScheduler
    {
        public void RequestRunNow() { }
        public void NotifyResourcesChanged() { }
    }

    private sealed class UnusedReadModel : IMonitoringReadModel
    {
        public Task<DashboardDto> GetDashboardAsync(CancellationToken ct) => throw new NotImplementedException();
        public Task<ResourceDetailDto?> GetResourceDetailAsync(int id, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<LatencyPointDto>> GetLatencySeriesAsync(int id, TimeSpan r, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<IncidentDto>> GetIncidentsAsync(bool o, int t, CancellationToken ct, HistoryFilter? f = null) => throw new NotImplementedException();
        public Task<IncidentDto?> GetIncidentAsync(long id, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<BriefFailureDto>> GetBriefFailuresAsync(int t, HistoryFilter f, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<TimelineDto>> GetTimelinesAsync(TimeSpan r, int? id, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<AlertDto>> GetAlertsAsync(bool a, int t, CancellationToken ct, HistoryFilter? f = null) => throw new NotImplementedException();
        public Task<AlertDto?> GetAlertAsync(long id, CancellationToken ct) => throw new NotImplementedException();
    }
}

