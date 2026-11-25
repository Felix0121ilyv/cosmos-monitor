namespace CosmosMonitor.Domain.Alerts;

/// <summary>
/// Aviso al usuario por una caída confirmada de un recurso con la campana activa.
/// Ciclo de vida: Nueva → Enterado (lo marca el usuario) → Resuelta (automático al recuperarse).
/// </summary>
public sealed class Alert
{
    public long Id { get; }
    public int ResourceId { get; }
    public long IncidentId { get; }
    public AlertPriority Priority { get; }
    public string Title { get; }

    /// <summary>Mensaje "qué pasó / qué no pasó / causa probable" al momento de crearse.</summary>
    public string Message { get; }

    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? AcknowledgedAt { get; private set; }
    public string? AcknowledgedBy { get; private set; }
    public DateTimeOffset? ResolvedAt { get; private set; }

    public bool IsResolved => ResolvedAt is not null;
    public bool IsAcknowledged => AcknowledgedAt is not null;

    public Alert(long id, int resourceId, long incidentId, AlertPriority priority, string title, string message, DateTimeOffset createdAt,
        DateTimeOffset? acknowledgedAt = null, string? acknowledgedBy = null, DateTimeOffset? resolvedAt = null)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("La alerta necesita un título.", nameof(title));

        Id = id;
        ResourceId = resourceId;
        IncidentId = incidentId;
        Priority = priority;
        Title = title;
        Message = message ?? "";
        CreatedAt = createdAt;
        AcknowledgedAt = acknowledgedAt;
        AcknowledgedBy = acknowledgedBy;
        ResolvedAt = resolvedAt;
    }

    public void Acknowledge(string user, DateTimeOffset at)
    {
        if (IsAcknowledged)
            return;

        AcknowledgedAt = at;
        AcknowledgedBy = string.IsNullOrWhiteSpace(user) ? "desconocido" : user;
    }

    public void Resolve(DateTimeOffset at)
    {
        if (!IsResolved)
            ResolvedAt = at;
    }
}
