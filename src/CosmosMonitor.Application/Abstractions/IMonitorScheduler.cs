namespace CosmosMonitor.Application.Abstractions;

/// <summary>Control del planificador de verificaciones (lo implementa el worker en segundo plano).</summary>
public interface IMonitorScheduler
{
    /// <summary>Verificar todos los recursos activos lo antes posible ("Verificar ahora").</summary>
    void RequestRunNow();

    /// <summary>El inventario cambió: recargarlo en el próximo ciclo.</summary>
    void NotifyResourcesChanged();
}
