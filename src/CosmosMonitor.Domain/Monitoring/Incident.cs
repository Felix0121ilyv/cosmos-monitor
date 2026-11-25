namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Una caída confirmada, desde que se confirma hasta que se confirma la recuperación.
/// </summary>
public sealed class Incident
{
    public long Id { get; }
    public int ResourceId { get; }
    public DateTimeOffset StartedAt { get; }

    /// <summary>Explicación de la caída (qué pruebas fallaron).</summary>
    public string Cause { get; }

    public DateTimeOffset? EndedAt { get; private set; }

    public bool IsOpen => EndedAt is null;

    public Incident(long id, int resourceId, DateTimeOffset startedAt, string cause, DateTimeOffset? endedAt = null)
    {
        if (endedAt is not null && endedAt < startedAt)
            throw new ArgumentException("El fin no puede ser anterior al inicio.", nameof(endedAt));

        Id = id;
        ResourceId = resourceId;
        StartedAt = startedAt;
        Cause = string.IsNullOrWhiteSpace(cause) ? "Sin detalle" : cause;
        EndedAt = endedAt;
    }

    public void Close(DateTimeOffset endedAt)
    {
        if (!IsOpen)
            throw new InvalidOperationException("El incidente ya está cerrado.");

        if (endedAt < StartedAt)
            throw new ArgumentException("El fin no puede ser anterior al inicio.", nameof(endedAt));

        EndedAt = endedAt;
    }

    /// <summary>Duración: hasta el cierre o, si sigue abierto, hasta <paramref name="now"/>.</summary>
    public TimeSpan Duration(DateTimeOffset now) => (EndedAt ?? now) - StartedAt;
}
