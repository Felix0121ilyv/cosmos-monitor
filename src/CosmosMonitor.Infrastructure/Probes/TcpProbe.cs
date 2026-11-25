using System.Diagnostics;
using System.Net.Sockets;
using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Infrastructure.Probes;

/// <summary>
/// Abre una conexión TCP al puerto declarado y la cierra de inmediato, sin enviar ningún dato.
/// Para el servidor es equivalente a alguien que abre RDP y cancela.
/// </summary>
public sealed class TcpProbe
{
    public async Task<ProbeResult> RunAsync(string host, ProbeDefinition probe, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(probe.Timeout);

        using var client = new TcpClient();
        var watch = Stopwatch.StartNew();

        try
        {
            await client.ConnectAsync(host, probe.Port!.Value, timeout.Token);
            watch.Stop();
            return ProbeResult.Ok(probe, watch.Elapsed, "puerto abierto");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ProbeResult.Failed(probe, $"sin respuesta en {probe.Timeout.TotalSeconds:0.#} s", FailureKind.Timeout);
        }
        catch (SocketException ex)
        {
            return ex.SocketErrorCode switch
            {
                // El rechazo lo envía el sistema del servidor: el equipo está encendido.
                SocketError.ConnectionRefused => ProbeResult.Failed(probe, "conexión rechazada (equipo encendido, puerto cerrado)", FailureKind.Refused, latency: watch.Elapsed),
                SocketError.HostNotFound or SocketError.NoData or SocketError.TryAgain => ProbeResult.Failed(probe, "no se pudo resolver el nombre", FailureKind.Dns),
                SocketError.HostUnreachable => ProbeResult.Failed(probe, "host inalcanzable", FailureKind.Unreachable),
                SocketError.NetworkUnreachable => ProbeResult.Failed(probe, "red inalcanzable", FailureKind.Unreachable),
                SocketError.TimedOut => ProbeResult.Failed(probe, "sin respuesta", FailureKind.Timeout),
                var other => ProbeResult.Failed(probe, other.ToString(), FailureKind.Other),
            };
        }
    }
}
