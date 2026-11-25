namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Máquina de estados que confirma caídas y recuperaciones antes de cambiar el estado visible.
///
///   Up/Slow ──falla──▶ Suspect ──(N fallos seguidos)──▶ Down
///   Suspect ──responde──▶ Up/Slow                    (falsa alarma descartada, sin alerta)
///   Down ──responde──▶ Recovering ──(M éxitos seguidos)──▶ Up/Slow
///   Recovering ──falla──▶ Down                        (el incidente sigue abierto)
///
/// Un resultado Inconclusive (red local caída) no cambia nada.
/// </summary>
public static class HealthStateMachine
{
    // Tope de los contadores: un recurso activo durante meses no debe desbordarlos.
    private const int CounterCap = 1_000_000;

    public static StatusTransition Apply(HealthState current, CheckEvaluation check, DateTimeOffset now, MonitorPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(policy);

        if (check.Outcome == CheckOutcome.Inconclusive)
            return new(current, current);

        var next = check.Outcome == CheckOutcome.Down
            ? OnFailure(current, check, now, policy)
            : OnSuccess(current, check, now, policy);

        return new(current, next);
    }

    /// <summary>Cuánto esperar hasta la próxima verificación según el estado.</summary>
    public static TimeSpan NextDelay(HealthState state, MonitorPolicy policy) =>
        state.IsConfirming ? policy.RetryInterval : policy.CheckInterval;

    private static HealthState OnFailure(HealthState current, CheckEvaluation check, DateTimeOffset now, MonitorPolicy policy)
    {
        var failures = Math.Min(current.ConsecutiveFailures + 1, CounterCap);

        var status = current.Status switch
        {
            // Ya caído o recayendo durante la recuperación: sigue caído.
            HealthStatus.Down or HealthStatus.Recovering => HealthStatus.Down,
            _ when failures >= policy.FailuresToConfirmDown => HealthStatus.Down,
            _ => HealthStatus.Suspect,
        };

        return current with
        {
            Status = status,
            Since = status == current.Status ? current.Since : now,
            ConsecutiveFailures = failures,
            ConsecutiveSuccesses = 0,
            LastCheckedAt = now,
            LastSummary = check.Summary,
        };
    }

    private static HealthState OnSuccess(HealthState current, CheckEvaluation check, DateTimeOffset now, MonitorPolicy policy)
    {
        var healthy = check.Outcome == CheckOutcome.Slow ? HealthStatus.Slow : HealthStatus.Up;
        var successes = Math.Min(current.ConsecutiveSuccesses + 1, CounterCap);

        var status = current.Status switch
        {
            HealthStatus.Down or HealthStatus.Recovering when successes < policy.SuccessesToConfirmUp => HealthStatus.Recovering,
            _ => healthy,
        };

        return current with
        {
            Status = status,
            Since = status == current.Status ? current.Since : now,
            ConsecutiveFailures = 0,
            ConsecutiveSuccesses = successes,
            LastCheckedAt = now,
            LastLatency = check.Latency,
            LastSummary = check.Summary,
        };
    }
}
