namespace CosmosMonitor.Application.Abstractions;

/// <summary>
/// Verifica la red de ESTE equipo antes de juzgar a los demás.
/// Si la red local no está disponible, ningún recurso se marca como caído.
/// </summary>
public interface INetworkSelfCheck
{
    Task<bool> IsNetworkAvailableAsync(CancellationToken cancellationToken);
}
