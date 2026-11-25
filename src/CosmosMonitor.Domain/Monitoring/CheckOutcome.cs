namespace CosmosMonitor.Domain.Monitoring;

/// <summary>Conclusión de UNA verificación (todas las pruebas de un recurso en un momento dado).</summary>
public enum CheckOutcome
{
    /// <summary>Respondió bien.</summary>
    Up = 1,

    /// <summary>Respondió bien, pero más lento que el umbral.</summary>
    Slow = 2,

    /// <summary>No respondió (o falló una prueba crítica).</summary>
    Down = 3,

    /// <summary>
    /// No se puede concluir nada: la red de ESTE equipo no estaba disponible.
    /// No cuenta ni a favor ni en contra del recurso. Esto evita marcar todo como caído cuando el problema es local.
    /// </summary>
    Inconclusive = 4,
}
