using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Infrastructure.Probes;

/// <summary>
/// Despacha cada prueba a su implementación y garantiza que nunca se escape una excepción.
/// Es además el ÚLTIMO candado antes de la red: un destino en la nube sin permiso no se contacta jamás.
/// </summary>
public sealed class ProbeRunner(IcmpProbe icmp, TcpProbe tcp, HttpProbe http, ICloudAccessPolicy cloud, ILogger<ProbeRunner> logger) : IProbeRunner
{
    public async Task<ProbeResult> RunAsync(string host, ProbeDefinition probe, CancellationToken cancellationToken)
    {
        var target = probe.Kind == ProbeKind.Http ? probe.Url?.Host ?? host : host;
        if (CloudTargets.IsCloud(target) && !cloud.IsAllowed(target))
        {
            logger.LogWarning("Bloqueado: {Target} está en la nube y no tiene permiso; no se envió nada.", target);
            return ProbeResult.Failed(probe, "no contactado: servicio en la nube sin permiso", FailureKind.Other);
        }

        try
        {
            return probe.Kind switch
            {
                ProbeKind.Icmp => await icmp.RunAsync(host, probe, cancellationToken),
                ProbeKind.Tcp => await tcp.RunAsync(host, probe, cancellationToken),
                ProbeKind.Http => await http.RunAsync(probe, cancellationToken),
                _ => ProbeResult.Failed(probe, "tipo de prueba no soportado"),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Fallo inesperado en {Probe} contra {Host}", probe.Describe(), host);
            return ProbeResult.Failed(probe, "error inesperado: " + ex.GetType().Name);
        }
    }
}
