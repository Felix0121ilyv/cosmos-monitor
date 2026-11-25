using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.UnitTests.Domain;

public class CheckEvaluatorTests
{
    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(1500);
    private static readonly ProbeDefinition Ping = ProbeDefinition.Icmp();
    private static readonly ProbeDefinition Rdp = ProbeDefinition.Tcp(3389);
    private static readonly ProbeDefinition Smb = ProbeDefinition.Tcp(445);
    private static readonly ProbeDefinition Site = ProbeDefinition.Http(new Uri("http://sitio.local/"));
    private static readonly ProbeDefinition Https = ProbeDefinition.Tcp(443);

    private static ProbeResult Ok(ProbeDefinition p, int ms = 5) => ProbeResult.Ok(p, TimeSpan.FromMilliseconds(ms));
    private static ProbeResult Fail(ProbeDefinition p) => ProbeResult.Failed(p, "timeout");

    [Fact]
    public void Servidor_que_bloquea_el_ping_pero_tiene_RDP_abierto_esta_activo()
    {
        // Este es justo el falso positivo de MonitoreoSIS: el ping falla, pero el servidor está vivo.
        var result = CheckEvaluator.Evaluate([Fail(Ping), Ok(Rdp, 12)], Slow);

        Assert.Equal(CheckOutcome.Up, result.Outcome);
        Assert.Equal(TimeSpan.FromMilliseconds(12), result.Latency);
    }

    [Fact]
    public void Servidor_sin_ninguna_respuesta_esta_caido()
    {
        var result = CheckEvaluator.Evaluate([Fail(Ping), Fail(Rdp), Fail(Smb)], Slow);

        Assert.Equal(CheckOutcome.Down, result.Outcome);
        Assert.Contains("Ping", result.Summary);
        Assert.Contains("RDP (3389)", result.Summary);
    }

    [Fact]
    public void Servidor_que_rechaza_la_conexion_esta_encendido()
    {
        // Un rechazo TCP lo envía el sistema operativo del servidor: el equipo está vivo.
        var refused = ProbeResult.Failed(Rdp, "conexión rechazada", FailureKind.Refused);

        var asServer = CheckEvaluator.Evaluate([Fail(Ping), refused], Slow, hostReachability: true);
        var asService = CheckEvaluator.Evaluate([Fail(Ping), refused], Slow, hostReachability: false);

        Assert.Equal(CheckOutcome.Up, asServer.Outcome);
        Assert.Contains("encendido", asServer.Summary);
        Assert.Equal(CheckOutcome.Down, asService.Outcome);
    }

    [Fact]
    public void Servidor_con_solo_timeouts_esta_caido_aunque_sea_modo_equipo()
    {
        var result = CheckEvaluator.Evaluate([Fail(Ping), ProbeResult.Failed(Rdp, "sin respuesta", FailureKind.Timeout)], Slow, hostReachability: true);

        Assert.Equal(CheckOutcome.Down, result.Outcome);
    }

    [Fact]
    public void Sin_pruebas_criticas_se_toma_la_latencia_mas_rapida()
    {
        var result = CheckEvaluator.Evaluate([Ok(Ping, 900), Ok(Rdp, 40)], Slow);

        Assert.Equal(CheckOutcome.Up, result.Outcome);
        Assert.Equal(TimeSpan.FromMilliseconds(40), result.Latency);
    }

    [Fact]
    public void Sitio_con_el_puerto_abierto_pero_HTTP_fallando_esta_caido()
    {
        // El servidor responde en el puerto 443, pero la aplicación no: para un sitio eso es caída.
        var result = CheckEvaluator.Evaluate([Ok(Https), Fail(Site)], Slow);

        Assert.Equal(CheckOutcome.Down, result.Outcome);
        Assert.Contains("HTTP", result.Summary);
    }

    [Fact]
    public void Sitio_que_responde_lento_se_marca_lento()
    {
        var result = CheckEvaluator.Evaluate([Ok(Https, 3), Ok(Site, 2300)], Slow);

        Assert.Equal(CheckOutcome.Slow, result.Outcome);
        Assert.Equal(TimeSpan.FromMilliseconds(2300), result.Latency);
    }

    [Fact]
    public void Si_la_red_de_este_equipo_no_esta_disponible_no_se_concluye_nada()
    {
        var result = CheckEvaluator.Evaluate([Fail(Ping), Fail(Rdp)], Slow, monitorNetworkAvailable: false);

        Assert.Equal(CheckOutcome.Inconclusive, result.Outcome);
    }

    [Fact]
    public void Sin_resultados_es_inconcluso()
    {
        Assert.Equal(CheckOutcome.Inconclusive, CheckEvaluator.Evaluate([], Slow).Outcome);
    }
}
