using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.UnitTests.Domain;

/// <summary>Diagnóstico por capas: servidor ↔ sitios, "qué pasó / qué no pasó".</summary>
public class DiagnosisBuilderTests
{
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(1500);

    private static ProbeOutcome PingOk => new(ProbeKind.Icmp, "Ping", true, FailureKind.None, null, 2, null);
    private static ProbeOutcome PingBlocked => new(ProbeKind.Icmp, "Ping", false, FailureKind.Timeout, "sin respuesta", null, null);
    private static ProbeOutcome RdpOk => new(ProbeKind.Tcp, "RDP (3389)", true, FailureKind.None, "puerto abierto", 3, null);
    private static ProbeOutcome RdpTimeout => new(ProbeKind.Tcp, "RDP (3389)", false, FailureKind.Timeout, "sin respuesta en 3 s", null, null);
    private static ProbeOutcome HttpOk => new(ProbeKind.Http, "HTTP https://sitio/", true, FailureKind.None, "HTTP 200", 120, 200);
    private static ProbeOutcome Http503 => new(ProbeKind.Http, "HTTP https://sitio/", false, FailureKind.HttpStatus, "HTTP 503 (se esperaba 200)", 40, 503);

    private static ResourceSnapshot Server(int id, string name, HealthStatus status, params ProbeOutcome[] probes) =>
        new(id, name, ResourceKind.Server, null, true, status, 3, probes);

    private static ResourceSnapshot Site(int id, string name, int? parent, HealthStatus status, params ProbeOutcome[] probes) =>
        new(id, name, ResourceKind.Website, parent, true, status, 120, probes);

    [Fact]
    public void Servidor_con_ping_bloqueado_pero_RDP_activo_dice_que_no_es_caida()
    {
        // El caso de srv-web-02 en MonitoreoSIS.
        var srv = Server(1, "srv-web-02", HealthStatus.Up, PingBlocked, RdpOk);

        var d = DiagnosisBuilder.Build(srv, [srv], Slow);

        Assert.Equal(DiagnosisLevel.Warning, d.Level);
        Assert.Contains("ping bloqueado", d.Headline);
        Assert.Contains(d.NotHappened, l => l.Contains("No es una caída") && l.Contains("RDP"));
        Assert.Contains("firewall", d.LikelyCause);
    }

    [Fact]
    public void Sitio_caido_con_servidor_activo_explica_que_el_problema_es_la_aplicacion()
    {
        var srv = Server(1, "SRV-APP-01", HealthStatus.Up, PingOk, RdpOk);
        var bitacora = Site(2, "Bitácora", 1, HealthStatus.Down, Http503);
        var guest = Site(3, "GuestApp", 1, HealthStatus.Up, HttpOk);
        var attendance = Site(4, "Attendance", 1, HealthStatus.Up, HttpOk);
        var all = new[] { srv, bitacora, guest, attendance };

        var d = DiagnosisBuilder.Build(bitacora, all, Slow);

        Assert.Equal(DiagnosisLevel.Problem, d.Level);
        Assert.Contains("el servidor SRV-APP-01 sigue en línea", d.Headline);
        Assert.Contains(d.Happened, l => l.Contains("503"));
        Assert.Contains(d.NotHappened, l => l.Contains("SRV-APP-01 sigue en línea"));
        Assert.Contains(d.NotHappened, l => l.Contains("Los otros 2 recursos de SRV-APP-01 responden"));
        Assert.Contains("app pool", d.LikelyCause);
    }

    [Fact]
    public void Servidor_activo_con_un_sitio_caido_lo_menciona()
    {
        var srv = Server(1, "SRV-APP-01", HealthStatus.Up, PingOk, RdpOk);
        var bitacora = Site(2, "Bitácora", 1, HealthStatus.Down, Http503);
        var guest = Site(3, "GuestApp", 1, HealthStatus.Up, HttpOk);

        var d = DiagnosisBuilder.Build(srv, [srv, bitacora, guest], Slow);

        Assert.Equal(DiagnosisLevel.Warning, d.Level);
        Assert.Contains(d.Happened, l => l.Contains("1 de 2") && l.Contains("Bitácora"));
        Assert.Contains(d.NotHappened, l => l.Contains("sigue en línea"));
    }

    [Fact]
    public void Servidor_caido_lista_los_sitios_afectados()
    {
        var srv = Server(1, "SRV-APP-01", HealthStatus.Down, PingBlocked, RdpTimeout);
        var a = Site(2, "Bitácora", 1, HealthStatus.Down, Http503);
        var b = Site(3, "GuestApp", 1, HealthStatus.Down, Http503);

        var d = DiagnosisBuilder.Build(srv, [srv, a, b], Slow);

        Assert.Equal(DiagnosisLevel.Problem, d.Level);
        Assert.Contains("no responde por ninguna vía", d.Headline);
        Assert.Contains(d.Happened, l => l.Contains("Afecta a 2 recursos") && l.Contains("Bitácora") && l.Contains("GuestApp"));
    }

    [Fact]
    public void Sitio_caido_porque_su_servidor_esta_caido()
    {
        var srv = Server(1, "SRV-APP-01", HealthStatus.Down, PingBlocked, RdpTimeout);
        var site = Site(2, "Bitácora", 1, HealthStatus.Down, Http503);

        var d = DiagnosisBuilder.Build(site, [srv, site], Slow);

        Assert.Contains("porque su servidor SRV-APP-01 no responde", d.Headline);
    }

    [Fact]
    public void Sitio_activo_con_servidor_caido_advierte_la_inconsistencia()
    {
        var srv = Server(1, "SRV-APP-01", HealthStatus.Down, PingBlocked, RdpTimeout);
        var site = Site(2, "Bitácora", 1, HealthStatus.Up, HttpOk);

        var d = DiagnosisBuilder.Build(site, [srv, site], Slow);

        Assert.Equal(DiagnosisLevel.Warning, d.Level);
        Assert.Contains("aunque su servidor SRV-APP-01 no", d.Headline);
    }

    [Fact]
    public void Recurso_en_pausa_o_pendiente_no_inventa_diagnostico()
    {
        var paused = new ResourceSnapshot(1, "X", ResourceKind.Server, null, false, HealthStatus.Up, null, []);
        var pending = new ResourceSnapshot(2, "Y", ResourceKind.Server, null, true, HealthStatus.Pending, null, []);

        Assert.Equal(DiagnosisLevel.Unknown, DiagnosisBuilder.Build(paused, [paused], Slow).Level);
        Assert.Equal(DiagnosisLevel.Unknown, DiagnosisBuilder.Build(pending, [pending], Slow).Level);
    }

    [Fact]
    public void Codigo_4xx_no_habitual_se_explica_como_firewall_web_y_no_como_caida()
    {
        var waf = new ProbeOutcome(ProbeKind.Http, "HTTP https://empresa.gob.do/", false, FailureKind.HttpStatus, "HTTP 470", 30, 470);
        var site = Site(1, "Portal web", null, HealthStatus.Down, waf);

        var d = DiagnosisBuilder.Build(site, [site], Slow);

        Assert.Contains("firewall web", d.LikelyCause);
        Assert.Contains("NO es una caída", d.LikelyCause);
    }

    [Theory]
    [InlineData(FailureKind.Dns, "DNS")]
    [InlineData(FailureKind.Tls, "Certificado")]
    [InlineData(FailureKind.Refused, "detenido")]
    [InlineData(FailureKind.Timeout, "No contesta a tiempo")]
    [InlineData(FailureKind.ContentMismatch, "contenido esperado")]
    public void Cada_tipo_de_fallo_tiene_su_causa_probable(FailureKind failure, string expected)
    {
        var probe = new ProbeOutcome(ProbeKind.Http, "HTTP https://sitio/", false, failure, "detalle", null, null);
        var site = Site(1, "Sitio", null, HealthStatus.Down, probe);

        var d = DiagnosisBuilder.Build(site, [site], Slow);

        Assert.Contains(expected, d.LikelyCause, StringComparison.OrdinalIgnoreCase);
    }
}
