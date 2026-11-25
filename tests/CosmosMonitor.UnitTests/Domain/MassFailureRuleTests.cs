using CosmosMonitor.Application.Monitoring;
using CosmosMonitor.Domain.Monitoring;

namespace CosmosMonitor.UnitTests.Domain;

public class MassFailureRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 23, 12, 17, 30, TimeSpan.FromHours(-4));
    private const int Me = 13;

    /// <summary>20 recursos sanos revisados hace 30 s; los primeros <paramref name="failing"/> fallaron.</summary>
    private static List<CheckObservation> Others(int failing, int total = 20) =>
        Enumerable.Range(100, total).Select(id => new CheckObservation(id, Now.AddSeconds(-30), id - 100 < failing)).ToList();

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)] // días normales: cuando cae un recurso de verdad fallan 0 a 3 más
    public void Pocos_fallos_a_la_vez_es_una_caida_real(int failing)
    {
        var v = MassFailureRule.Evaluate(Others(failing), Me, Now);
        Assert.False(v.IsLocalProblem);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(8)]  // 23-nov 12:17: el servidor de monitoreo "caído" con 8 recursos más fallando
    [InlineData(10)] // 23-nov 12:54: PC sin memoria
    public void Muchos_fallos_a_la_vez_es_problema_de_este_equipo(int failing)
    {
        var v = MassFailureRule.Evaluate(Others(failing), Me, Now);
        Assert.True(v.IsLocalProblem);
        Assert.Equal(failing, v.Failing);
        Assert.Equal(20, v.Checked);
    }

    [Fact]
    public void Exige_tambien_una_parte_minima_de_los_revisados()
    {
        // 4 de 40 = 10 %: no alcanza el 20 %.
        Assert.False(MassFailureRule.Evaluate(Others(4, total: 40), Me, Now).IsLocalProblem);
    }

    [Fact]
    public void No_se_cuenta_a_si_mismo_ni_lo_viejo()
    {
        var recent = Others(3);
        recent.Add(new(Me, Now.AddSeconds(-5), Failed: true));                 // él mismo
        recent.Add(new(200, Now - MassFailureRule.Window - TimeSpan.FromSeconds(1), Failed: true)); // fuera de la ventana

        var v = MassFailureRule.Evaluate(recent, Me, Now);
        Assert.False(v.IsLocalProblem);
        Assert.Equal(3, v.Failing);
        Assert.Equal(20, v.Checked);
    }

    [Fact]
    public void Un_recurso_que_fallo_y_volvio_en_la_ventana_cuenta_como_fallando()
    {
        var recent = Others(3);
        recent.Add(new(150, Now.AddSeconds(-60), Failed: true));
        recent.Add(new(150, Now.AddSeconds(-10), Failed: false));

        var v = MassFailureRule.Evaluate(recent, Me, Now);
        Assert.Equal(4, v.Failing);
        Assert.Equal(21, v.Checked);
    }

    [Fact]
    public void La_pizarra_recuerda_el_aviso_solo_dos_minutos()
    {
        var clock = new ManualClock(Now);
        var board = new RecentChecksBoard(clock);
        foreach (var o in Others(6))
            board.Record(o.ResourceId, o.At, o.Failed);

        Assert.True(board.Evaluate(Me, Now).IsLocalProblem);
        Assert.NotNull(board.CurrentLocalProblem);

        clock.Time += MassFailureRule.Window + TimeSpan.FromSeconds(1);
        Assert.Null(board.CurrentLocalProblem);
    }
}

internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Time { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Time.ToUniversalTime();
}
