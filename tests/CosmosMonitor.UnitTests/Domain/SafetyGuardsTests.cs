using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.UnitTests.Domain;

/// <summary>
/// Protecciones que garantizan que el monitor nunca cargue ni "escanee" los servidores.
/// </summary>
public class SafetyGuardsTests
{
    [Fact]
    public void No_permite_verificar_mas_seguido_que_cada_15_segundos()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MonitorPolicy(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(3), 4, 2, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void No_permite_reintentos_mas_seguidos_que_cada_3_segundos()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new MonitorPolicy(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1), 4, 2, TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void No_permite_mas_de_8_pruebas_por_recurso()
    {
        var probes = Enumerable.Range(1, 9).Select(i => ProbeDefinition.Tcp(1000 + i));

        Assert.Throws<ArgumentException>(() => new Resource(1, "SRV", "10.0.0.1", ResourceKind.Server, probes));
    }

    [Fact]
    public void No_permite_pruebas_repetidas()
    {
        Assert.Throws<ArgumentException>(() =>
            new Resource(1, "SRV", "10.0.0.1", ResourceKind.Server, [ProbeDefinition.Tcp(3389), ProbeDefinition.Tcp(3389)]));
    }

    [Fact]
    public void Recurso_necesita_al_menos_una_prueba()
    {
        Assert.Throws<ArgumentException>(() => new Resource(1, "SRV", "10.0.0.1", ResourceKind.Server, []));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(70000)]
    public void Puerto_TCP_fuera_de_rango_no_se_acepta(int port)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProbeDefinition.Tcp(port));
    }

    [Fact]
    public void HTTP_solo_acepta_urls_http_o_https()
    {
        Assert.Throws<ArgumentException>(() => ProbeDefinition.Http(new Uri("ftp://servidor/")));
    }

    [Fact]
    public void Timeout_fuera_de_rango_no_se_acepta()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ProbeDefinition.Icmp(TimeSpan.FromMinutes(5)));
    }

    [Theory]
    [InlineData("miservidor.database.windows.net")]
    [InlineData("MISERVIDOR.DATABASE.WINDOWS.NET.")]
    [InlineData("miapp.azurewebsites.net")]
    [InlineData("algo.cloudapp.azure.com")]
    [InlineData("bucket.s3.amazonaws.com")]
    public void Se_reconocen_los_hosts_de_Azure_y_otras_nubes(string host)
    {
        Assert.True(CloudTargets.IsCloud(host));
    }

    [Theory]
    [InlineData("srv-web-02")]
    [InlineData("bitacora.empresa.com.do")]
    [InlineData("empresa.gob.do")]
    [InlineData("windows.net.empresa.com.do")]
    public void Hosts_internos_no_son_nube(string host)
    {
        Assert.False(CloudTargets.IsCloud(host));
    }

    [Fact]
    public void Se_detectan_URLs_de_nube_dentro_de_las_pruebas()
    {
        var r = new Resource(0, "X", "sitio.local", ResourceKind.Website, [ProbeDefinition.Http(new Uri("https://miapp.azurewebsites.net/"))], isActive: false);

        Assert.Equal(["miapp.azurewebsites.net"], CloudTargets.CloudHostsOf(r));
    }

    [Fact]
    public void Un_recurso_no_puede_depender_de_si_mismo()
    {
        Assert.Throws<ArgumentException>(() => new Resource(5, "X", "h", ResourceKind.Website, [ProbeDefinition.Tcp(443)], dependsOnId: 5));
    }

    [Fact]
    public void Incidente_calcula_su_duracion()
    {
        var start = new DateTimeOffset(2026, 11, 19, 8, 0, 0, TimeSpan.Zero);
        var incident = new Incident(1, 1, start, "sin respuesta");

        Assert.Equal(TimeSpan.FromMinutes(10), incident.Duration(start.AddMinutes(10)));

        incident.Close(start.AddMinutes(3));
        Assert.False(incident.IsOpen);
        Assert.Equal(TimeSpan.FromMinutes(3), incident.Duration(start.AddMinutes(10)));
        Assert.Throws<InvalidOperationException>(() => incident.Close(start.AddMinutes(4)));
    }
}
