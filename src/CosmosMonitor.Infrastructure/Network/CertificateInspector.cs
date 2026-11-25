using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

namespace CosmosMonitor.Infrastructure.Network;

/// <summary>Certificado que presenta un sitio HTTPS.</summary>
public sealed record CertificateInfo(string Subject, string Issuer, DateTimeOffset NotAfter, bool NameMatches);

/// <summary>
/// Lee el certificado de un sitio HTTPS: abre la conexión, hace el saludo TLS y la cierra.
/// No envía ninguna petición HTTP ni datos. Acepta cualquier certificado (también vencido) para poder leerlo.
/// </summary>
public static class CertificateInspector
{
    public static async Task<(CertificateInfo? Certificate, string? Error)> InspectAsync(string host, int port, TimeSpan timeout, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(timeout);
        var nameMatches = true;

        try
        {
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port, cts.Token);
            await using var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false, (_, _, _, errors) =>
            {
                nameMatches = (errors & SslPolicyErrors.RemoteCertificateNameMismatch) == 0;
                return true;
            });

            await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, cts.Token);
            if (ssl.RemoteCertificate is null)
                return (null, "el servidor no presentó certificado");

            using var cert = new X509Certificate2(ssl.RemoteCertificate);
            return (new CertificateInfo(cert.GetNameInfo(X509NameType.SimpleName, false), cert.GetNameInfo(X509NameType.SimpleName, true),
                new DateTimeOffset(cert.NotAfter.ToUniversalTime(), TimeSpan.Zero), nameMatches), null);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (null, "sin respuesta");
        }
        catch (Exception ex) when (ex is SocketException or IOException or AuthenticationException)
        {
            var reset = ex is SocketException { SocketErrorCode: SocketError.ConnectionReset } || ex.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionReset };
            return (null, reset ? "el servidor cortó la conexión al iniciar HTTPS" : ex is SocketException s && s.SocketErrorCode == SocketError.ConnectionRefused ? "conexión rechazada" : "no se pudo establecer HTTPS");
        }
    }
}
