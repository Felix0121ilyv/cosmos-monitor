using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Convierte los resultados de las pruebas de un recurso en una conclusión (Up / Slow / Down).
///
/// Reglas contra falsos positivos:
///  - Si el recurso tiene pruebas críticas, TODAS las críticas deben pasar.
///  - Si no tiene críticas (caso típico de un servidor), basta con que responda CUALQUIER prueba.
///    Así, un servidor que bloquea el ping pero tiene RDP abierto NO se marca como caído.
///  - En modo "alcance de equipo" (servidores), un rechazo de conexión también prueba que el equipo
///    está encendido: el rechazo lo envía su propio sistema operativo.
/// </summary>
public static class CheckEvaluator
{
    public static CheckEvaluation Evaluate(
        IReadOnlyList<ProbeResult> results,
        TimeSpan slowThreshold,
        bool monitorNetworkAvailable = true,
        bool hostReachability = false)
    {
        ArgumentNullException.ThrowIfNull(results);

        if (!monitorNetworkAvailable)
            return new(CheckOutcome.Inconclusive, null, "Sin datos: la red de este equipo no está disponible", results);

        if (results.Count == 0)
            return new(CheckOutcome.Inconclusive, null, "Sin pruebas ejecutadas", results);

        var critical = results.Where(r => r.Probe.IsCritical).ToList();

        if (critical.Count > 0)
        {
            var failedCritical = critical.Where(r => !r.Success).ToList();
            if (failedCritical.Count > 0)
                return new(CheckOutcome.Down, null, "Falló: " + Describe(failedCritical), results);

            // Con pruebas críticas, la latencia de referencia es la peor de ellas (lo que el usuario sufre).
            var latency = critical.Max(r => r.Latency ?? TimeSpan.Zero);
            return Classify(latency, slowThreshold, critical, results);
        }

        var successes = results.Where(r => r.Success).ToList();
        if (successes.Count > 0)
        {
            // Sin críticas, basta una respuesta: la referencia es la más rápida.
            var best = successes.Min(r => r.Latency ?? TimeSpan.Zero);
            return Classify(best, slowThreshold, successes, results);
        }

        if (hostReachability)
        {
            var alive = results.Where(r => r.ProvesHostAlive).ToList();
            if (alive.Count > 0)
                return new(CheckOutcome.Up, null, "El equipo está encendido (rechaza conexiones): " + Describe(alive), results);
        }

        return new(CheckOutcome.Down, null, "No respondió ninguna prueba: " + Describe(results), results);
    }

    private static CheckEvaluation Classify(TimeSpan latency, TimeSpan slowThreshold, IReadOnlyList<ProbeResult> basis, IReadOnlyList<ProbeResult> all)
    {
        var outcome = latency >= slowThreshold ? CheckOutcome.Slow : CheckOutcome.Up;
        var label = outcome == CheckOutcome.Slow ? "Lento" : "Responde";
        return new(outcome, latency, $"{label}: {Describe(basis)}", all);
    }

    /// <summary>Texto legible: "Ping 2 ms; RDP (3389): sin respuesta en 3 s".</summary>
    public static string Describe(IEnumerable<ProbeResult> results) =>
        string.Join("; ", results.Select(r =>
        {
            var name = r.Probe.Describe();
            if (r.Success)
                return $"{name} {Math.Round(r.Latency?.TotalMilliseconds ?? 0)} ms";
            return string.IsNullOrWhiteSpace(r.Detail) ? $"{name}: falló" : $"{name}: {r.Detail}";
        }));
}
