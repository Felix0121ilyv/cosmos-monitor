namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Tiempos y umbrales del monitoreo.
/// Los mínimos están fijados en el dominio para que nunca se pueda configurar algo que cargue a los servidores.
/// </summary>
public sealed record MonitorPolicy
{
    public static readonly TimeSpan MinCheckInterval = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan MinRetryInterval = TimeSpan.FromSeconds(3);

    /// <summary>Cada cuánto se verifica un recurso en estado normal.</summary>
    public TimeSpan CheckInterval { get; }

    /// <summary>Cada cuánto se reintenta mientras se confirma una caída o una recuperación.</summary>
    public TimeSpan RetryInterval { get; }

    /// <summary>
    /// Fallos SEGUIDOS necesarios para declarar caído: el fallo inicial más los reintentos.
    /// Ej.: 4 = 1 fallo + 3 reintentos fallidos.
    /// </summary>
    public int FailuresToConfirmDown { get; }

    /// <summary>Éxitos SEGUIDOS necesarios para declarar recuperado tras una caída.</summary>
    public int SuccessesToConfirmUp { get; }

    /// <summary>A partir de esta latencia la respuesta se considera lenta.</summary>
    public TimeSpan SlowThreshold { get; }

    public MonitorPolicy(TimeSpan checkInterval, TimeSpan retryInterval, int failuresToConfirmDown, int successesToConfirmUp, TimeSpan slowThreshold)
    {
        if (checkInterval < MinCheckInterval)
            throw new ArgumentOutOfRangeException(nameof(checkInterval), $"El intervalo mínimo es {MinCheckInterval.TotalSeconds} s.");

        if (retryInterval < MinRetryInterval)
            throw new ArgumentOutOfRangeException(nameof(retryInterval), $"El reintento mínimo es {MinRetryInterval.TotalSeconds} s.");

        if (retryInterval > checkInterval)
            throw new ArgumentOutOfRangeException(nameof(retryInterval), "El reintento no puede ser mayor que el intervalo normal.");

        if (failuresToConfirmDown is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(failuresToConfirmDown), "Debe estar entre 1 y 10.");

        if (successesToConfirmUp is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(successesToConfirmUp), "Debe estar entre 1 y 10.");

        if (slowThreshold <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(slowThreshold), "El umbral de lentitud debe ser positivo.");

        CheckInterval = checkInterval;
        RetryInterval = retryInterval;
        FailuresToConfirmDown = failuresToConfirmDown;
        SuccessesToConfirmUp = successesToConfirmUp;
        SlowThreshold = slowThreshold;
    }

    /// <summary>Valores por defecto: cada 30 s, reintento cada 5 s, 1+3 fallos para caída, 2 éxitos para recuperación, lento desde 1.5 s.</summary>
    public static MonitorPolicy Default { get; } = new(
        checkInterval: TimeSpan.FromSeconds(30),
        retryInterval: TimeSpan.FromSeconds(5),
        failuresToConfirmDown: 4,
        successesToConfirmUp: 2,
        slowThreshold: TimeSpan.FromMilliseconds(1500));
}
