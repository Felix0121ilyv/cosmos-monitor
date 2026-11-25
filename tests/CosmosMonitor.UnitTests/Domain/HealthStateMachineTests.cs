using CosmosMonitor.Domain.Monitoring;

namespace CosmosMonitor.UnitTests.Domain;

public class HealthStateMachineTests
{
    private static readonly MonitorPolicy Policy = MonitorPolicy.Default; // 1 + 3 fallos para caída, 2 éxitos para recuperación
    private static readonly DateTimeOffset T0 = new(2026, 11, 19, 8, 0, 0, TimeSpan.FromHours(-4));

    private static readonly CheckEvaluation Up = new(CheckOutcome.Up, TimeSpan.FromMilliseconds(10), "ok", []);
    private static readonly CheckEvaluation SlowCheck = new(CheckOutcome.Slow, TimeSpan.FromSeconds(2), "lento", []);
    private static readonly CheckEvaluation Down = new(CheckOutcome.Down, null, "sin respuesta", []);
    private static readonly CheckEvaluation Inconclusive = new(CheckOutcome.Inconclusive, null, "sin red", []);

    /// <summary>Aplica una secuencia de verificaciones y devuelve todas las transiciones.</summary>
    private static List<StatusTransition> Run(HealthState start, params CheckEvaluation[] checks)
    {
        var transitions = new List<StatusTransition>();
        var state = start;
        var now = T0;

        foreach (var check in checks)
        {
            now = now.AddSeconds(5);
            var t = HealthStateMachine.Apply(state, check, now, Policy);
            transitions.Add(t);
            state = t.Current;
        }

        return transitions;
    }

    private static HealthState UpState() => Run(HealthState.Initial(T0), Up)[^1].Current;

    private static HealthState DownState() => Run(UpState(), Down, Down, Down, Down)[^1].Current;

    [Fact]
    public void Primera_verificacion_correcta_pasa_a_activo()
    {
        var t = Run(HealthState.Initial(T0), Up)[0];

        Assert.Equal(HealthStatus.Up, t.Current.Status);
        Assert.False(t.OpensIncident);
    }

    [Fact]
    public void Un_solo_fallo_no_marca_caido_solo_sospechoso_y_sin_alerta()
    {
        var t = Run(UpState(), Down)[0];

        Assert.Equal(HealthStatus.Suspect, t.Current.Status);
        Assert.False(t.OpensIncident);
        Assert.Equal(Policy.RetryInterval, HealthStateMachine.NextDelay(t.Current, Policy));
    }

    [Fact]
    public void Fallo_momentaneo_que_se_recupera_no_genera_ningun_incidente()
    {
        // El caso típico de falso positivo: falla un par de veces y vuelve a responder.
        var transitions = Run(UpState(), Down, Down, Up);

        Assert.DoesNotContain(transitions, t => t.OpensIncident);
        Assert.Equal(HealthStatus.Up, transitions[^1].Current.Status);
    }

    [Fact]
    public void Cuatro_fallos_seguidos_confirman_la_caida_y_abren_incidente()
    {
        var transitions = Run(UpState(), Down, Down, Down, Down);

        Assert.Equal([HealthStatus.Suspect, HealthStatus.Suspect, HealthStatus.Suspect, HealthStatus.Down],
            transitions.Select(t => t.Current.Status));
        Assert.Single(transitions, t => t.OpensIncident);
        Assert.True(transitions[^1].OpensIncident);
    }

    [Fact]
    public void Seguir_caido_no_abre_otro_incidente()
    {
        var t = Run(DownState(), Down, Down);

        Assert.All(t, x => Assert.Equal(HealthStatus.Down, x.Current.Status));
        Assert.DoesNotContain(t, x => x.OpensIncident);
    }

    [Fact]
    public void Tras_una_caida_necesita_dos_exitos_para_cerrar_el_incidente()
    {
        var transitions = Run(DownState(), Up, Up);

        Assert.Equal(HealthStatus.Recovering, transitions[0].Current.Status);
        Assert.False(transitions[0].ClosesIncident);
        Assert.Equal(HealthStatus.Up, transitions[1].Current.Status);
        Assert.True(transitions[1].ClosesIncident);
    }

    [Fact]
    public void Si_recae_durante_la_recuperacion_vuelve_a_caido_sin_abrir_otro_incidente()
    {
        var transitions = Run(DownState(), Up, Down);

        Assert.Equal(HealthStatus.Down, transitions[1].Current.Status);
        Assert.False(transitions[1].OpensIncident);
        Assert.False(transitions[1].ClosesIncident);
    }

    [Fact]
    public void Respuesta_lenta_marca_lento_y_vuelve_a_activo()
    {
        var transitions = Run(UpState(), SlowCheck, Up);

        Assert.Equal(HealthStatus.Slow, transitions[0].Current.Status);
        Assert.Equal(HealthStatus.Up, transitions[1].Current.Status);
    }

    [Fact]
    public void Resultado_inconcluso_no_cambia_nada()
    {
        var down = DownState();
        var t = Run(down, Inconclusive)[0];

        Assert.Same(down, t.Current);
        Assert.False(t.StatusChanged);
    }

    [Fact]
    public void Since_solo_cambia_cuando_cambia_el_estado()
    {
        var transitions = Run(UpState(), Up, Up);

        Assert.Equal(transitions[0].Current.Since, transitions[1].Current.Since);
    }

    [Fact]
    public void En_estado_normal_espera_el_intervalo_completo()
    {
        Assert.Equal(Policy.CheckInterval, HealthStateMachine.NextDelay(UpState(), Policy));
    }
}
