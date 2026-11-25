using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Application.Abstractions;

/// <summary>
/// Ejecuta una prueba contra un host. La implementación NUNCA debe lanzar excepciones:
/// cualquier error se devuelve como <see cref="ProbeResult.Failed"/>.
/// </summary>
public interface IProbeRunner
{
    Task<ProbeResult> RunAsync(string host, ProbeDefinition probe, CancellationToken cancellationToken);
}
