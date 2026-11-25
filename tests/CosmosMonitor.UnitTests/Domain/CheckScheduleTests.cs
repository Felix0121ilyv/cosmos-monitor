using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Monitoring;

namespace CosmosMonitor.UnitTests.Domain;

public class CheckScheduleTests
{
    private static TimeSpan S(int seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void Cada_prioridad_usa_su_propio_intervalo()
    {
        var schedule = new CheckSchedule(critical: S(30), high: S(60), medium: S(120), low: S(300));

        Assert.Equal(S(30), schedule.For(AlertPriority.Critical));
        Assert.Equal(S(60), schedule.For(AlertPriority.High));
        Assert.Equal(S(120), schedule.For(AlertPriority.Medium));
        Assert.Equal(S(300), schedule.For(AlertPriority.Low));
    }

    [Theory]
    [InlineData(29)]   // menos de 30 s cargaría a los servidores
    [InlineData(301)]  // más de 5 min dejaría un recurso casi sin vigilar
    [InlineData(0)]
    public void Rechaza_intervalos_fuera_de_30_segundos_a_5_minutos(int seconds)
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() => new CheckSchedule(S(60), S(60), S(seconds), S(60)));
        Assert.Contains("Media", ex.Message);
    }

    [Theory]
    [InlineData(10, 30)]    // por debajo del mínimo → 30 s
    [InlineData(60, 60)]
    [InlineData(900, 300)]  // por encima del máximo → 5 min
    public void Uniforme_ajusta_el_intervalo_a_los_limites(int seconds, int expected)
    {
        var schedule = CheckSchedule.Uniform(S(seconds));

        Assert.All(Enum.GetValues<AlertPriority>(), p => Assert.Equal(S(expected), schedule.For(p)));
    }

    [Fact]
    public void Las_opciones_del_selector_estan_dentro_de_los_limites()
    {
        Assert.All(CheckSchedule.OptionsSeconds, s => Assert.InRange(S(s), CheckSchedule.Min, CheckSchedule.Max));
    }
}
