using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CosmosMonitor.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure.Network;

/// <summary>
/// Comprueba la red de este equipo:
///  1. Que haya alguna interfaz de red conectada.
///  2. Que responda la puerta de enlace (o los hosts configurados).
/// Si la puerta de enlace bloquea el ping desde el principio, no se usa como señal (solo cuenta la interfaz),
/// para no provocar el problema contrario: nunca poder juzgar nada.
/// El resultado se guarda 10 s para no repetir la comprobación en cada recurso.
/// </summary>
public sealed class NetworkSelfCheck(IOptions<CosmosMonitorOptions> options, TimeProvider clock, ILogger<NetworkSelfCheck> logger) : INetworkSelfCheck
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PingTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private bool _cachedValue = true;
    private bool _anyHostEverAnswered;
    private bool _warnedNoAnswer;

    public async Task<bool> IsNetworkAvailableAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (clock.GetUtcNow() - _cachedAt < CacheFor)
                return _cachedValue;

            var available = await EvaluateAsync(cancellationToken);
            if (available != _cachedValue)
                logger.Log(available ? LogLevel.Information : LogLevel.Warning, "Red de este equipo: {State}", available ? "disponible" : "NO disponible");

            _cachedValue = available;
            _cachedAt = clock.GetUtcNow();
            return available;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<bool> EvaluateAsync(CancellationToken cancellationToken)
    {
        if (!NetworkInterface.GetIsNetworkAvailable())
            return false;

        var hosts = options.Value.SelfCheckHosts.Where(h => !string.IsNullOrWhiteSpace(h)).ToList();
        if (hosts.Count == 0)
            hosts = DefaultGateways().Select(ip => ip.ToString()).ToList();

        if (hosts.Count == 0)
            return true;

        foreach (var host in hosts)
        {
            // Dos intentos por host: un paquete perdido no debe dejar a ciegas todo el monitor.
            for (var attempt = 0; attempt < 2; attempt++)
            {
                if (await PingAsync(host, cancellationToken))
                {
                    _anyHostEverAnswered = true;
                    return true;
                }
            }
        }

        if (!_anyHostEverAnswered)
        {
            if (!_warnedNoAnswer)
            {
                logger.LogInformation("La puerta de enlace ({Hosts}) no responde al ping; se usará solo el estado de la interfaz de red.", string.Join(", ", hosts));
                _warnedNoAnswer = true;
            }
            return true;
        }

        return false;
    }

    private static async Task<bool> PingAsync(string host, CancellationToken cancellationToken)
    {
        try
        {
            using var ping = new Ping();
            var reply = await ping.SendPingAsync(host, PingTimeout, cancellationToken: cancellationToken);
            return reply.Status == IPStatus.Success;
        }
        catch (PingException)
        {
            return false;
        }
    }

    private static IEnumerable<IPAddress> DefaultGateways() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses)
            .Select(g => g.Address)
            .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any))
            .Distinct();
}
