namespace CosmosMonitor.Domain.Monitoring;

/// <summary>Estado confirmado de un recurso (lo que se muestra en el dashboard).</summary>
public enum HealthStatus
{
    /// <summary>Todavía no se ha verificado.</summary>
    Pending = 0,

    /// <summary>Activo.</summary>
    Up = 1,

    /// <summary>Activo, pero lento.</summary>
    Slow = 2,

    /// <summary>Falló al menos una vez; se está confirmando con reintentos rápidos. NO genera alerta.</summary>
    Suspect = 3,

    /// <summary>Caída confirmada. Abre un incidente.</summary>
    Down = 4,

    /// <summary>Volvió a responder después de una caída; se está confirmando antes de cerrar el incidente.</summary>
    Recovering = 5,
}
