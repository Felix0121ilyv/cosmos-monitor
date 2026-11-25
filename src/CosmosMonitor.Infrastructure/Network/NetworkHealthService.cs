using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure.Network;

/// <summary>Un servidor DNS y si respondió en la última revisión.</summary>
public sealed record DnsServerState(string Server, bool Ok, double? LatencyMs);

/// <summary>DNS de la empresa. State: Ok, Partial (alguno no responde), Down (ninguno), Unknown.</summary>
public sealed record DnsHealth(string State, string? TestName, IReadOnlyList<DnsServerState> Servers, string Detail, DateTimeOffset? Since);

/// <summary>Salida a internet. State: Ok, Down, Unknown, Disabled (sin permiso para contactar afuera).</summary>
public sealed record InternetHealth(string State, string Detail, DateTimeOffset? Since);

/// <summary>Si el nombre de un sitio existe en internet. State: Public, InternalOnly, PrivateIp, Unknown.</summary>
public sealed record SitePublication(int ResourceId, string Name, string Host, string State, string? PublicAddress);

/// <summary>Certificado de un sitio. State: Ok, Expiring, Critical, Expired, NameMismatch, Error.</summary>
public sealed record SiteCertificate(int ResourceId, string Name, string Url, string State, DateTimeOffset? NotAfter, int? DaysLeft, string? Subject, string? Error);

public sealed record NetworkHealthSnapshot(
    DateTimeOffset? CheckedAt,
    bool LocalNetwork,
    DnsHealth Dns,
    InternetHealth Internet,
    DateTimeOffset? SitesCheckedAt,
    IReadOnlyList<SitePublication> Publication,
    IReadOnlyList<SiteCertificate> Certificates)
{
    public static NetworkHealthSnapshot Initial { get; } = new(null, true,
        new DnsHealth("Unknown", null, [], "Aún sin revisar.", null),
        new InternetHealth("Unknown", "Aún sin revisar.", null), null, [], []);
}

/// <summary>
/// Vigila la red de la empresa desde este equipo, solo con preguntas pasivas:
///  - DNS interno: pregunta directa (sin caché de Windows) a cada servidor DNS.
///  - Internet: pregunta a los DNS públicos permitidos; si no contestan, intenta conectar a su puerto 443.
///  - Publicación: pregunta a un DNS público si el nombre de cada sitio existe en internet.
///  - Certificados: lee el certificado HTTPS de cada sitio (solo el saludo TLS, sin petición HTTP).
/// Igual que con los recursos, no avisa por un solo fallo: pide varias revisiones seguidas.
/// Todo vive en memoria (no hay tablas nuevas); tras reiniciar se recalcula en segundos.
/// </summary>
public sealed class NetworkHealthService(
    IOptions<CosmosMonitorOptions> options,
    INetworkSelfCheck selfCheck,
    ICloudAccessPolicy cloud,
    TimeProvider clock,
    ILogger<NetworkHealthService> logger)
{
    // Los DNS a veces tardan más de 2 s en contestar (medido el 20-nov): margen amplio y un reintento.
    private static readonly TimeSpan DnsTimeout = TimeSpan.FromSeconds(5);
    private const int DnsAttempts = 2;
    private static readonly TimeSpan CertificateTimeout = TimeSpan.FromSeconds(8);

    private readonly Dictionary<string, int> _dnsFailures = new(StringComparer.Ordinal);
    private int _internetFailures;

    public NetworkHealthSnapshot Current { get; private set; } = NetworkHealthSnapshot.Initial;

    private NetworkHealthOptions Opts => options.Value.Network;

    /// <summary>Revisión rápida (cada 30 s): DNS interno e internet.</summary>
    public async Task CheckFastAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var previous = Current;

        if (!await selfCheck.IsNetworkAvailableAsync(cancellationToken))
        {
            // Sin red en ESTE equipo: no se culpa al DNS ni a internet.
            Current = previous with
            {
                CheckedAt = now,
                LocalNetwork = false,
                Dns = previous.Dns with { State = "Unknown", Detail = "Este equipo no tiene red; no se puede juzgar el DNS." },
                Internet = previous.Internet with { State = "Unknown", Detail = "Este equipo no tiene red; no se puede juzgar internet." },
            };
            return;
        }

        var dns = await CheckInternalDnsAsync(previous.Dns, now, cancellationToken);
        var internet = await CheckInternetAsync(previous.Internet, now, cancellationToken);
        Current = Current with { CheckedAt = now, LocalNetwork = true, Dns = dns, Internet = internet };
    }

    /// <summary>Revisión lenta (cada hora): certificados y publicación en internet de los sitios.</summary>
    public async Task CheckSitesAsync(IReadOnlyList<Resource> resources, CancellationToken cancellationToken)
    {
        var sites = resources.Where(r => r.IsActive && r.Kind == ResourceKind.Website).ToList();
        var certificates = await CheckCertificatesAsync(sites, cancellationToken);
        var publication = Current.Internet.State == "Ok" ? await CheckPublicationAsync(sites, cancellationToken) : Current.Publication;

        Current = Current with { SitesCheckedAt = clock.GetUtcNow(), Certificates = certificates, Publication = publication };
    }

    // ---------------- DNS interno ----------------

    private async Task<DnsHealth> CheckInternalDnsAsync(DnsHealth previous, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var servers = InternalDnsServers();
        var testName = string.IsNullOrWhiteSpace(Opts.InternalDnsTestName) ? IPGlobalProperties.GetIPGlobalProperties().DomainName : Opts.InternalDnsTestName;

        if (servers.Count == 0)
            return new DnsHealth("Unknown", testName, [], "Este equipo no tiene servidores DNS configurados.", previous.Since);
        if (string.IsNullOrWhiteSpace(testName))
            return new DnsHealth("Unknown", null, [], "No hay un nombre de prueba (el equipo no está en un dominio).", previous.Since);

        var states = new List<DnsServerState>();
        foreach (var server in servers)
        {
            var answer = await AskAsync(server, testName, cancellationToken);
            var key = server.ToString();
            _dnsFailures[key] = answer.ServerHealthy ? 0 : _dnsFailures.GetValueOrDefault(key) + 1;
            // Un servidor solo cuenta como caído tras varios fallos seguidos.
            var ok = _dnsFailures[key] < Opts.FailuresToConfirm;
            states.Add(new DnsServerState(key, ok, answer.ServerHealthy ? Math.Round(answer.Latency.TotalMilliseconds, 1) : null));
        }

        var failing = states.Where(s => !s.Ok).Select(s => s.Server).ToList();
        var (state, detail) = failing.Count switch
        {
            0 => ("Ok", $"Los {states.Count} servidores DNS responden."),
            _ when failing.Count == states.Count => ("Down", "Ningún servidor DNS responde: los nombres no se resuelven y los sitios por nombre se verán caídos."),
            _ => ("Partial", $"No responde {string.Join(", ", failing)}; el resto sí. Funciona, pero sin respaldo."),
        };

        var since = state == previous.State ? previous.Since ?? now : now;
        if (state != previous.State && previous.State != "Unknown")
            logger.Log(state == "Ok" ? LogLevel.Information : LogLevel.Warning, "DNS interno: {State}. {Detail}", state, detail);

        return new DnsHealth(state, testName, states, detail, since);
    }

    private List<IPAddress> InternalDnsServers()
    {
        if (Opts.InternalDnsServers.Count > 0)
            return Opts.InternalDnsServers.Select(s => IPAddress.TryParse(s, out var ip) ? ip : null).OfType<IPAddress>().ToList();

        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().DnsAddresses)
            .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork)
            .Distinct()
            .ToList();
    }

    // ---------------- Internet ----------------

    private List<IPAddress> PublicDnsServers() =>
        Opts.PublicDnsServers.Select(s => IPAddress.TryParse(s, out var ip) ? ip : null).OfType<IPAddress>().ToList();

    private async Task<InternetHealth> CheckInternetAsync(InternetHealth previous, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var servers = PublicDnsServers();
        if (servers.Count == 0)
            return new InternetHealth("Disabled", "No hay servicios externos permitidos para comprobar internet.", null);

        var reached = await ReachesInternetAsync(servers, cancellationToken);
        _internetFailures = reached is null ? _internetFailures + 1 : 0;

        string state, detail;
        if (reached is not null)
            (state, detail) = ("Ok", $"Hay salida a internet ({reached}).");
        else if (_internetFailures >= Opts.FailuresToConfirm)
            (state, detail) = ("Down", "Sin salida a internet: no responde ningún servicio externo. La red interna puede seguir funcionando.");
        else
            return previous; // un solo fallo: se espera a confirmar

        var since = state == previous.State ? previous.Since ?? now : now;
        if (state != previous.State && previous.State != "Unknown")
            logger.Log(state == "Ok" ? LogLevel.Information : LogLevel.Warning, "Internet: {State}. {Detail}", state, detail);

        return new InternetHealth(state, detail, since);
    }

    /// <summary>Devuelve qué respondió (para mostrarlo), o null si nada respondió.</summary>
    private async Task<string?> ReachesInternetAsync(List<IPAddress> servers, CancellationToken cancellationToken)
    {
        foreach (var server in servers)
        {
            var answer = await AskAsync(server, Opts.InternetTestName, cancellationToken);
            if (answer.ServerHealthy)
                return $"DNS público {server} en {answer.Latency.TotalMilliseconds:0} ms";
        }

        // Puede que el firewall bloquee las consultas DNS hacia afuera: se prueba el puerto 443 antes de avisar.
        foreach (var server in servers)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(DnsTimeout);
            try
            {
                using var tcp = new TcpClient();
                await tcp.ConnectAsync(server, 443, cts.Token);
                return $"{server}:443";
            }
            catch (Exception ex) when (ex is SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
            {
                // siguiente
            }
        }

        return null;
    }

    // ---------------- Publicación en internet ----------------

    private async Task<IReadOnlyList<SitePublication>> CheckPublicationAsync(List<Resource> sites, CancellationToken cancellationToken)
    {
        var servers = PublicDnsServers();
        var result = new List<SitePublication>();
        if (servers.Count == 0)
            return result;

        foreach (var site in sites)
        {
            var host = HostOf(site);
            if (host is null || IPAddress.TryParse(host, out _))
                continue; // con una IP no hay nombre que publicar

            var answer = DnsAnswer.NoResponse;
            foreach (var server in servers)
            {
                answer = await AskAsync(server, host, cancellationToken);
                if (answer.ServerHealthy)
                    break;
            }

            var publicIp = answer.Addresses.FirstOrDefault(ip => !DnsQuery.IsPrivate(ip));
            var state = !answer.ServerHealthy ? "Unknown"
                : answer.ResponseCode == DnsAnswer.NameError || answer.Addresses.Count == 0 ? "InternalOnly"
                : publicIp is null ? "PrivateIp"
                : "Public";
            result.Add(new SitePublication(site.Id, site.Name, host, state, publicIp?.ToString()));
        }

        return result;
    }

    // ---------------- Certificados ----------------

    private async Task<IReadOnlyList<SiteCertificate>> CheckCertificatesAsync(List<Resource> sites, CancellationToken cancellationToken)
    {
        var result = new List<SiteCertificate>();
        var now = clock.GetUtcNow();

        foreach (var site in sites)
        {
            foreach (var url in site.Probes.Where(p => p.Kind == ProbeKind.Http && p.Url?.Scheme == Uri.UriSchemeHttps).Select(p => p.Url!).DistinctBy(u => (u.Host, u.Port)))
            {
                if (CloudTargets.IsCloud(url.Host) && !cloud.IsAllowed(url.Host))
                    continue; // nube sin permiso: no se contacta

                var (cert, error) = await CertificateInspector.InspectAsync(url.Host, url.Port, CertificateTimeout, cancellationToken);
                if (cert is null)
                {
                    result.Add(new SiteCertificate(site.Id, site.Name, url.ToString(), "Error", null, null, null, error));
                    continue;
                }

                var days = (int)Math.Floor((cert.NotAfter - now).TotalDays);
                var state = cert.NotAfter <= now ? "Expired"
                    : days <= Opts.CertificateCriticalDays ? "Critical"
                    : days <= Opts.CertificateWarningDays ? "Expiring"
                    : !cert.NameMatches ? "NameMismatch"
                    : "Ok";
                result.Add(new SiteCertificate(site.Id, site.Name, url.ToString(), state, cert.NotAfter, days, cert.Subject, null));
            }
        }

        var bad = result.Count(c => c.State is "Expired" or "Critical");
        if (bad > 0)
            logger.LogWarning("Certificados: {Count} vencidos o por vencer en {Days} días o menos.", bad, Opts.CertificateCriticalDays);

        return result;
    }

    /// <summary>Pregunta al DNS con reintento: una respuesta lenta o perdida no cuenta como fallo.</summary>
    private static async Task<DnsAnswer> AskAsync(IPAddress server, string name, CancellationToken cancellationToken)
    {
        var answer = DnsAnswer.NoResponse;
        for (var attempt = 0; attempt < DnsAttempts && !answer.ServerHealthy; attempt++)
            answer = await DnsQuery.QueryAsync(server, name, DnsTimeout, cancellationToken);
        return answer;
    }

    private static string? HostOf(Resource site) =>
        site.Probes.FirstOrDefault(p => p.Url is not null)?.Url?.Host ?? (string.IsNullOrWhiteSpace(site.Host) ? null : site.Host);
}
