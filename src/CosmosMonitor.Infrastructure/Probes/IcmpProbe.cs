using System.Net.NetworkInformation;
using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Infrastructure.Probes;

/// <summary>Ping estándar: un único paquete ICMP de 32 bytes (lo mismo que hace el comando ping).</summary>
public sealed class IcmpProbe
{
    private static readonly byte[] Payload = new byte[32];

    public async Task<ProbeResult> RunAsync(string host, ProbeDefinition probe, CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, probe.Timeout, Payload, new PingOptions(ttl: 64, dontFragment: false), cancellationToken);

            return reply.Status switch
            {
                IPStatus.Success => ProbeResult.Ok(probe, TimeSpan.FromMilliseconds(reply.RoundtripTime), $"respuesta de {reply.Address}"),
                IPStatus.TimedOut => ProbeResult.Failed(probe, "sin respuesta (puede estar bloqueado por firewall)", FailureKind.Timeout),
                IPStatus.DestinationHostUnreachable => ProbeResult.Failed(probe, "host inalcanzable", FailureKind.Unreachable),
                IPStatus.DestinationNetworkUnreachable => ProbeResult.Failed(probe, "red inalcanzable", FailureKind.Unreachable),
                IPStatus.TtlExpired => ProbeResult.Failed(probe, "TTL expirado", FailureKind.Unreachable),
                var other => ProbeResult.Failed(probe, other.ToString(), FailureKind.Other),
            };
        }
        catch (PingException ex) when (ex.InnerException is System.Net.Sockets.SocketException)
        {
            return ProbeResult.Failed(probe, "no se pudo resolver el nombre", FailureKind.Dns);
        }
        catch (PingException)
        {
            return ProbeResult.Failed(probe, "error al enviar el ping", FailureKind.Other);
        }
    }
}
