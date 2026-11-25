namespace CosmosMonitor.Domain.Alerts;

/// <summary>Importancia de un recurso. Decide el color, la rapidez y la insistencia de la alerta.</summary>
public enum AlertPriority
{
    Low = 1,
    Medium = 2,
    High = 3,
    Critical = 4,
}

/// <summary>Color de la alerta en pantalla.</summary>
public enum AlertColor
{
    Green = 0,
    Yellow = 1,
    Orange = 2,
    Red = 3,
    DarkRed = 4,
}
