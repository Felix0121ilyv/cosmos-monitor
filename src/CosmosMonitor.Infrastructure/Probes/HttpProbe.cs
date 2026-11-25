using System.Diagnostics;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.Infrastructure.Probes;

/// <summary>
/// Petición HTTP GET. No envía credenciales ni cookies.
/// Solo se lee el cuerpo (máx. 256 KB) si hay un texto esperado que comprobar.
/// </summary>
public sealed class HttpProbe(IHttpClientFactory httpClientFactory)
{
    public const string ClientName = "probe";
    private const int MaxBodyBytes = 256 * 1024;

    public async Task<ProbeResult> RunAsync(ProbeDefinition probe, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(probe.Timeout);

        var client = httpClientFactory.CreateClient(ClientName);
        using var request = new HttpRequestMessage(HttpMethod.Get, probe.Url);
        var watch = Stopwatch.StartNew();

        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var latency = watch.Elapsed;
            var code = (int)response.StatusCode;

            if (code != probe.ExpectedStatusCode)
                return ProbeResult.Failed(probe, $"HTTP {code} (se esperaba {probe.ExpectedStatusCode})", FailureKind.HttpStatus, code, latency);

            if (probe.ExpectedContent is { } expected)
            {
                var body = await ReadLimitedAsync(response, timeout.Token);
                if (!body.Contains(expected, StringComparison.OrdinalIgnoreCase))
                    return ProbeResult.Failed(probe, $"HTTP {code}, pero no aparece el texto esperado \"{Shorten(expected)}\"", FailureKind.ContentMismatch, code, latency);
            }

            return ProbeResult.Ok(probe, latency, $"HTTP {code}", code);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ProbeResult.Failed(probe, $"sin respuesta en {probe.Timeout.TotalSeconds:0.#} s", FailureKind.Timeout);
        }
        catch (HttpRequestException ex)
        {
            return Classify(probe, ex);
        }
    }

    private static ProbeResult Classify(ProbeDefinition probe, HttpRequestException ex)
    {
        var socket = FindInner<SocketException>(ex);

        if (ex.HttpRequestError == HttpRequestError.NameResolutionError || socket?.SocketErrorCode is SocketError.HostNotFound or SocketError.NoData)
            return ProbeResult.Failed(probe, "no se pudo resolver el nombre", FailureKind.Dns);

        if (ex.HttpRequestError == HttpRequestError.SecureConnectionError || FindInner<AuthenticationException>(ex) is not null)
        {
            // El servidor cortó la conexión en pleno saludo HTTPS (caso visitante:4044, 20-nov). Antes se resumía
            // como "error de certificado"; se dice lo que de verdad pasó y la causa típica en IIS.
            if (socket?.SocketErrorCode == SocketError.ConnectionReset)
                return ProbeResult.Failed(probe, "el servidor cortó la conexión al iniciar HTTPS (sitio detenido o sin certificado válido en ese puerto)", FailureKind.Tls);

            return ProbeResult.Failed(probe, "error de certificado o TLS", FailureKind.Tls);
        }

        return socket?.SocketErrorCode switch
        {
            SocketError.ConnectionRefused => ProbeResult.Failed(probe, "conexión rechazada (servicio detenido o puerto cerrado)", FailureKind.Refused),
            SocketError.TimedOut => ProbeResult.Failed(probe, "sin respuesta", FailureKind.Timeout),
            SocketError.HostUnreachable or SocketError.NetworkUnreachable => ProbeResult.Failed(probe, "destino inalcanzable", FailureKind.Unreachable),
            _ => ProbeResult.Failed(probe, "error HTTP: " + ex.HttpRequestError, FailureKind.Other),
        };
    }

    private static async Task<string> ReadLimitedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[MaxBodyBytes];
        var total = 0;
        int read;
        while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), cancellationToken)) > 0)
            total += read;

        return Encoding.UTF8.GetString(buffer, 0, total);
    }

    private static T? FindInner<T>(Exception ex) where T : Exception
    {
        for (var e = ex.InnerException; e is not null; e = e.InnerException)
        {
            if (e is T match)
                return match;
        }
        return null;
    }

    private static string Shorten(string s) => s.Length <= 40 ? s : s[..40] + "…";
}
