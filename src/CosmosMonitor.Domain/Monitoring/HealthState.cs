namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Estado vivo de un recurso: el estado confirmado más los contadores que usa la máquina de estados.
/// Es inmutable; cada verificación produce uno nuevo.
/// </summary>
/// <param name="Status">Estado confirmado.</param>
/// <param name="Since">Desde cuándo está en ese estado.</param>
/// <param name="ConsecutiveFailures">Fallos seguidos (se usa en Suspect / Down).</param>
/// <param name="ConsecutiveSuccesses">Éxitos seguidos (se usa en Recovering).</param>
/// <param name="LastCheckedAt">Última verificación concluyente.</param>
/// <param name="LastLatency">Latencia de la última respuesta correcta.</param>
/// <param name="LastSummary">Explicación legible de la última verificación.</param>
public sealed record HealthState(
    HealthStatus Status,
    DateTimeOffset Since,
    int ConsecutiveFailures,
    int ConsecutiveSuccesses,
    DateTimeOffset? LastCheckedAt,
    TimeSpan? LastLatency,
    string? LastSummary)
{
    public static HealthState Initial(DateTimeOffset now) =>
        new(HealthStatus.Pending, now, 0, 0, null, null, null);

    /// <summary>Si está en confirmación (de caída o de recuperación) y toca reintentar rápido.</summary>
    public bool IsConfirming => Status is HealthStatus.Suspect or HealthStatus.Recovering;

    /// <summary>Si, para efectos de incidentes, el recurso se considera caído.</summary>
    public bool CountsAsDown => Status is HealthStatus.Down or HealthStatus.Recovering;
}
