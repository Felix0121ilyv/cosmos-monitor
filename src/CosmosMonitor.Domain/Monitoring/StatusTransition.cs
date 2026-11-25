namespace CosmosMonitor.Domain.Monitoring;

/// <summary>Cambio producido por una verificación: estado anterior, estado nuevo y sus consecuencias.</summary>
public sealed record StatusTransition(HealthState Previous, HealthState Current)
{
    public bool StatusChanged => Previous.Status != Current.Status;

    /// <summary>Se confirmó una caída: hay que abrir un incidente y avisar.</summary>
    public bool OpensIncident => !Previous.CountsAsDown && Current.Status == HealthStatus.Down;

    /// <summary>Se confirmó la recuperación: hay que cerrar el incidente y avisar.</summary>
    public bool ClosesIncident => Previous.CountsAsDown && !Current.CountsAsDown;
}
