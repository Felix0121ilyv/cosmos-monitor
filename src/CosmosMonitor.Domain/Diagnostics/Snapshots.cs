using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.Domain.Diagnostics;

/// <summary>Resultado de una prueba en la última verificación (lo que se guarda para diagnosticar).</summary>
public sealed record ProbeOutcome(
    ProbeKind Kind,
    string Label,
    bool Success,
    FailureKind Failure,
    string? Detail,
    double? LatencyMs,
    int? HttpStatusCode)
{
    public static ProbeOutcome From(ProbeResult r) =>
        new(r.Probe.Kind, r.Probe.Describe(), r.Success, r.Failure, r.Detail, r.Latency?.TotalMilliseconds, r.HttpStatusCode);
}

/// <summary>Foto del estado de un recurso para el diagnóstico.</summary>
/// <param name="DependsOnId">Recurso del que depende (ej. la app depende de su base).</param>
/// <param name="PendingPermission">En pausa porque está en la nube y no hay permiso para contactarlo.</param>
public sealed record ResourceSnapshot(
    int Id,
    string Name,
    ResourceKind Kind,
    int? ParentId,
    bool IsActive,
    HealthStatus Status,
    double? LatencyMs,
    IReadOnlyList<ProbeOutcome> LastProbes,
    int? DependsOnId = null,
    bool PendingPermission = false)
{
    public bool IsHealthy => IsActive && Status is HealthStatus.Up or HealthStatus.Slow;
    public bool IsDown => IsActive && Status is HealthStatus.Down;
    public bool IsConfirming => IsActive && Status is HealthStatus.Suspect or HealthStatus.Recovering;
}

public enum DiagnosisLevel
{
    /// <summary>Todo bien.</summary>
    Ok = 0,

    /// <summary>En verificación o sin datos aún.</summary>
    Info = 1,

    /// <summary>Funciona, pero hay algo que mirar (lento, ping bloqueado, hijos con problemas).</summary>
    Warning = 2,

    /// <summary>Caído.</summary>
    Problem = 3,

    /// <summary>En pausa o pendiente.</summary>
    Unknown = 4,
}

/// <summary>
/// Explicación en palabras del estado de un recurso.
/// </summary>
/// <param name="Headline">Resumen de una línea.</param>
/// <param name="Happened">Qué pasó.</param>
/// <param name="NotHappened">Qué NO pasó (lo que sigue funcionando).</param>
/// <param name="LikelyCause">Causa probable.</param>
public sealed record Diagnosis(
    DiagnosisLevel Level,
    string Headline,
    IReadOnlyList<string> Happened,
    IReadOnlyList<string> NotHappened,
    string? LikelyCause);
