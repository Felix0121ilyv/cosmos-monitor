using CosmosMonitor.Domain.Monitoring;

namespace CosmosMonitor.Application.Monitoring;

/// <summary>
/// Pizarra en memoria (sin tablas) con las verificaciones de los últimos minutos de los recursos sanos.
/// La comparten todas las verificaciones para aplicar <see cref="MassFailureRule"/>: si fallan muchos a la vez,
/// el problema es de este equipo y no se declaran caídas.
/// </summary>
public sealed class RecentChecksBoard(TimeProvider clock)
{
    private readonly Lock _lock = new();
    private readonly List<CheckObservation> _recent = [];
    private MassFailureVerdict? _lastLocalProblem;
    private DateTimeOffset _lastLocalProblemAt;

    public void Record(int resourceId, DateTimeOffset at, bool failed)
    {
        lock (_lock)
        {
            _recent.Add(new(resourceId, at, failed));
            _recent.RemoveAll(o => o.At < at - MassFailureRule.Window);
        }
    }

    /// <summary>Aplica la regla para un recurso que acaba de fallar.</summary>
    public MassFailureVerdict Evaluate(int resourceId, DateTimeOffset now)
    {
        lock (_lock)
        {
            var verdict = MassFailureRule.Evaluate(_recent, resourceId, now);
            if (verdict.IsLocalProblem)
            {
                _lastLocalProblem = verdict;
                _lastLocalProblemAt = now;
            }
            return verdict;
        }
    }

    /// <summary>Falla masiva detectada en los últimos 2 minutos (para el aviso del Panel), o null.</summary>
    public MassFailureVerdict? CurrentLocalProblem
    {
        get
        {
            lock (_lock)
            {
                return _lastLocalProblem is not null && clock.GetUtcNow() - _lastLocalProblemAt <= MassFailureRule.Window
                    ? _lastLocalProblem
                    : null;
            }
        }
    }
}
