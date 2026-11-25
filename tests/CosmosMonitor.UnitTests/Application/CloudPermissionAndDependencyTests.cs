using CosmosMonitor.Application.Resources;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using CosmosMonitor.Infrastructure.Probes;
using Microsoft.Extensions.Logging.Abstractions;
using static CosmosMonitor.UnitTests.Application.ImportServiceTests;

namespace CosmosMonitor.UnitTests.Application;

/// <summary>"Permiso pendiente" para la nube y dependencias entre recursos (app → base de datos).</summary>
public class CloudPermissionAndDependencyTests
{
    private const string Azure = "miservidor.database.windows.net";

    private static ResourceInput AzureDb(bool active) =>
        new("Base Bitácora (Azure)", Azure, "Database", "Bases de datos", active, [new ProbeInput("Tcp", Port: 1433)]);

    [Fact]
    public async Task Sin_permiso_no_se_puede_activar_un_recurso_en_la_nube()
    {
        var service = new ResourceService(new InMemoryResources(), new NoopScheduler(), new AllowList());

        var result = await service.CreateAsync(AzureDb(active: true), CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Contains("permiso pendiente", result.Errors[0]);
    }

    [Fact]
    public async Task Sin_permiso_si_se_puede_guardar_en_pausa()
    {
        var repo = new InMemoryResources();
        var service = new ResourceService(repo, new NoopScheduler(), new AllowList());

        var result = await service.CreateAsync(AzureDb(active: false), CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.False(repo.Items.Single().IsActive);
    }

    [Fact]
    public async Task Con_el_nombre_autorizado_se_puede_activar()
    {
        var service = new ResourceService(new InMemoryResources(), new NoopScheduler(), new AllowList(Azure));

        var result = await service.CreateAsync(AzureDb(active: true), CancellationToken.None);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task El_ultimo_candado_no_envia_nada_a_la_nube_sin_permiso()
    {
        // HttpProbe no se usa: si el candado fallara, la prueba TCP intentaría conectar.
        var runner = new ProbeRunner(new IcmpProbe(), new TcpProbe(), new HttpProbe(null!), new AllowList(), NullLogger<ProbeRunner>.Instance);

        var result = await runner.RunAsync(Azure, ProbeDefinition.Tcp(1433), CancellationToken.None);

        Assert.False(result.Success);
        Assert.Contains("sin permiso", result.Detail);
        Assert.Null(result.Latency);
    }

    [Fact]
    public async Task La_dependencia_debe_existir()
    {
        var service = new ResourceService(new InMemoryResources(), new NoopScheduler(), new AllowList());
        var input = new ResourceInput("Bitácora", "bitacora.local", "Website", null, true,
            [new ProbeInput("Http", Url: "https://bitacora.local/")], DependsOnId: 99);

        var result = await service.CreateAsync(input, CancellationToken.None);

        Assert.Contains("dependencia", result.Errors[0]);
    }

    // ---- Diagnóstico con dependencias ----

    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(1500);
    private static readonly ProbeOutcome HttpOk = new(ProbeKind.Http, "HTTP https://bitacora/", true, FailureKind.None, "HTTP 200", 85, 200);
    private static readonly ProbeOutcome Http500 = new(ProbeKind.Http, "HTTP https://bitacora/", false, FailureKind.HttpStatus, "HTTP 500", 40, 500);

    private static ResourceSnapshot AzureSnapshot =>
        new(10, "Base Bitácora (Azure)", ResourceKind.Database, null, false, HealthStatus.Pending, null, [], null, PendingPermission: true);

    private static ResourceSnapshot App(HealthStatus status, ProbeOutcome probe) =>
        new(20, "API_Bitacora", ResourceKind.Website, null, true, status, 85, [probe], DependsOnId: 10);

    [Fact]
    public void Base_en_pausa_se_deduce_funcionando_si_la_app_responde()
    {
        var app = App(HealthStatus.Up, HttpOk);

        var d = DiagnosisBuilder.Build(AzureSnapshot, [AzureSnapshot, app], Slow);

        Assert.Contains("permiso pendiente", d.Headline);
        Assert.Contains("funciona", d.Headline);
        Assert.Contains(d.NotHappened, l => l.Contains("API_Bitacora responde"));
    }

    [Fact]
    public void Base_en_pausa_avisa_si_la_app_que_la_usa_falla()
    {
        var app = App(HealthStatus.Down, Http500);

        var d = DiagnosisBuilder.Build(AzureSnapshot, [AzureSnapshot, app], Slow);

        Assert.Equal(DiagnosisLevel.Warning, d.Level);
        Assert.Contains(d.Happened, l => l.Contains("API_Bitacora está caído"));
    }

    [Fact]
    public void App_que_responde_confirma_que_su_base_funciona()
    {
        var app = App(HealthStatus.Up, HttpOk);

        var d = DiagnosisBuilder.Build(app, [AzureSnapshot, app], Slow);

        Assert.Contains(d.NotHappened, l => l.Contains("Base Bitácora (Azure) está funcionando"));
    }

    [Fact]
    public void App_caida_menciona_que_puede_ser_su_base_con_permiso_pendiente()
    {
        var app = App(HealthStatus.Down, Http500);

        var d = DiagnosisBuilder.Build(app, [AzureSnapshot, app], Slow);

        Assert.Contains("Base Bitácora (Azure)", d.LikelyCause);
        Assert.Contains("permiso pendiente", d.LikelyCause);
    }

    [Fact]
    public void Recurso_en_pausa_sin_dependientes_solo_dice_que_esta_en_pausa()
    {
        var d = DiagnosisBuilder.Build(AzureSnapshot, [AzureSnapshot], Slow);

        Assert.Equal(DiagnosisLevel.Unknown, d.Level);
        Assert.Contains("permiso pendiente", d.Headline);
    }
}
