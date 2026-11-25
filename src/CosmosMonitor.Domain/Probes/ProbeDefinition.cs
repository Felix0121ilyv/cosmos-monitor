namespace CosmosMonitor.Domain.Probes;

/// <summary>
/// Una prueba configurada para un recurso.
/// Se crea solo con los métodos de fábrica, que validan que la prueba sea pasiva y razonable.
/// </summary>
public sealed record ProbeDefinition
{
    public static readonly TimeSpan MinTimeout = TimeSpan.FromSeconds(1);
    public static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(30);
    public const int MaxExpectedContentLength = 200;

    public ProbeKind Kind { get; }

    /// <summary>Puerto TCP (solo para <see cref="ProbeKind.Tcp"/>).</summary>
    public int? Port { get; }

    /// <summary>URL absoluta http/https (solo para <see cref="ProbeKind.Http"/>).</summary>
    public Uri? Url { get; }

    /// <summary>Código HTTP esperado (solo para <see cref="ProbeKind.Http"/>).</summary>
    public int? ExpectedStatusCode { get; }

    /// <summary>Texto que debe aparecer en la página (opcional, solo HTTP).</summary>
    public string? ExpectedContent { get; }

    /// <summary>
    /// Si es crítica, su fallo basta para considerar caído el recurso (ej. el HTTP de un sitio web).
    /// Si ninguna prueba es crítica, el recurso está activo cuando responde CUALQUIERA de ellas.
    /// </summary>
    public bool IsCritical { get; }

    public TimeSpan Timeout { get; }

    private ProbeDefinition(ProbeKind kind, int? port, Uri? url, int? expectedStatusCode, string? expectedContent, bool isCritical, TimeSpan timeout)
    {
        if (timeout < MinTimeout || timeout > MaxTimeout)
            throw new ArgumentOutOfRangeException(nameof(timeout), $"El timeout debe estar entre {MinTimeout.TotalSeconds} y {MaxTimeout.TotalSeconds} segundos.");

        Kind = kind;
        Port = port;
        Url = url;
        ExpectedStatusCode = expectedStatusCode;
        ExpectedContent = expectedContent;
        IsCritical = isCritical;
        Timeout = timeout;
    }

    public static ProbeDefinition Icmp(TimeSpan? timeout = null, bool isCritical = false) =>
        new(ProbeKind.Icmp, null, null, null, null, isCritical, timeout ?? TimeSpan.FromSeconds(2));

    public static ProbeDefinition Tcp(int port, TimeSpan? timeout = null, bool isCritical = false)
    {
        if (port is < 1 or > 65535)
            throw new ArgumentOutOfRangeException(nameof(port), "El puerto debe estar entre 1 y 65535.");

        return new(ProbeKind.Tcp, port, null, null, null, isCritical, timeout ?? TimeSpan.FromSeconds(3));
    }

    public static ProbeDefinition Http(Uri url, int expectedStatusCode = 200, TimeSpan? timeout = null, bool isCritical = true, string? expectedContent = null)
    {
        ArgumentNullException.ThrowIfNull(url);

        if (!url.IsAbsoluteUri || (url.Scheme != Uri.UriSchemeHttp && url.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("La URL debe ser absoluta y usar http o https.", nameof(url));

        if (expectedStatusCode is < 100 or > 599)
            throw new ArgumentOutOfRangeException(nameof(expectedStatusCode), "El código HTTP esperado debe estar entre 100 y 599.");

        expectedContent = string.IsNullOrWhiteSpace(expectedContent) ? null : expectedContent.Trim();
        if (expectedContent is { Length: > MaxExpectedContentLength })
            throw new ArgumentException($"El texto esperado admite como máximo {MaxExpectedContentLength} caracteres.", nameof(expectedContent));

        return new(ProbeKind.Http, null, url, expectedStatusCode, expectedContent, isCritical, timeout ?? TimeSpan.FromSeconds(10));
    }

    /// <summary>Texto corto para mostrar en pantalla: "Ping", "RDP (3389)", "HTTP https://…".</summary>
    public string Describe() => Kind switch
    {
        ProbeKind.Icmp => "Ping",
        ProbeKind.Tcp => WellKnownPorts.Describe(Port!.Value),
        ProbeKind.Http => $"HTTP {Url}",
        _ => Kind.ToString(),
    };
}

/// <summary>Nombres amigables de puertos comunes.</summary>
public static class WellKnownPorts
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [21] = "FTP",
        [22] = "SSH",
        [25] = "SMTP",
        [53] = "DNS",
        [80] = "HTTP",
        [135] = "RPC",
        [389] = "LDAP",
        [443] = "HTTPS",
        [445] = "SMB",
        [1433] = "SQL Server",
        [3306] = "MySQL",
        [3389] = "RDP",
        [5432] = "PostgreSQL",
        [5985] = "WinRM",
    };

    public static string Describe(int port) => Names.TryGetValue(port, out var name) ? $"{name} ({port})" : $"TCP {port}";
}
