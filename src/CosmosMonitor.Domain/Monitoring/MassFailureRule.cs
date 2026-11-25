namespace CosmosMonitor.Domain.Monitoring;

/// <summary>Una verificación reciente de un recurso que estaba sano (Activo, Lento o Sospechoso).</summary>
public sealed record CheckObservation(int ResourceId, DateTimeOffset At, bool Failed);

/// <summary>Resultado de la regla: cuántos OTROS recursos sanos fallaron en la ventana y cuántos se revisaron.</summary>
public sealed record MassFailureVerdict(bool IsLocalProblem, int Failing, int Checked);

/// <summary>
/// Falla masiva = el problema es de ESTE equipo, no de los recursos.
///
/// Si en los últimos 2 minutos fallaron a la vez varios recursos que estaban sanos, lo más probable es que
/// este equipo no pueda conectarse (sin puertos libres, sin memoria, cable o Wi-Fi inestable), aunque la
/// puerta de enlace siga respondiendo al ping. En ese caso no se declara ninguna caída.
///
/// Calibrada con el historial real (19 al 23-nov-2026): cuando cae un recurso de verdad, fallan a la vez
/// 0 a 3 recursos más; cuando el problema fue de este equipo, fallaban 5 a 10.
/// Los recursos ya caídos (ej. uno que lleva días sin responder) no cuentan: solo se registran los sanos.
/// </summary>
public static class MassFailureRule
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    /// <summary>Mínimo de OTROS recursos sanos fallando a la vez.</summary>
    public const int MinFailingResources = 4;

    /// <summary>Y que sean al menos esta parte de los recursos revisados en la ventana.</summary>
    public const double MinFailingShare = 0.20;

    public static MassFailureVerdict Evaluate(IEnumerable<CheckObservation> recent, int resourceId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(recent);

        var from = now - Window;
        var others = recent
            .Where(o => o.ResourceId != resourceId && o.At >= from && o.At <= now)
            .GroupBy(o => o.ResourceId)
            .ToList();

        var checkedCount = others.Count;
        var failing = others.Count(g => g.Any(o => o.Failed));

        var isLocal = failing >= MinFailingResources && failing >= checkedCount * MinFailingShare;
        return new(isLocal, failing, checkedCount);
    }

    public static string Describe(MassFailureVerdict verdict) =>
        $"Sin datos: {verdict.Failing} de {verdict.Checked} recursos fallan a la vez; " +
        "parece un problema de la red de este equipo, no del recurso.";
}
