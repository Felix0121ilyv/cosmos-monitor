using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Resultado de una verificación: la conclusión, la latencia que se toma como referencia
/// y el detalle de cada prueba.
/// </summary>
public sealed record CheckEvaluation(
    CheckOutcome Outcome,
    TimeSpan? Latency,
    string Summary,
    IReadOnlyList<ProbeResult> Results);
