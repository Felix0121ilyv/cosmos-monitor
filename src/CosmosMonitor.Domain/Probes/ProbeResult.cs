namespace CosmosMonitor.Domain.Probes;

/// <summary>
/// Resultado de ejecutar una prueba una vez.
/// Se guarda tal cual para poder explicar siempre POR QUÉ un recurso tomó un estado.
/// </summary>
/// <param name="Probe">La prueba que se ejecutó.</param>
/// <param name="Success">Si la prueba respondió como se esperaba.</param>
/// <param name="Latency">Tiempo de respuesta (null si no respondió).</param>
/// <param name="Detail">Detalle legible: "HTTP 200", "sin respuesta en 3 s", "conexión rechazada"…</param>
/// <param name="Failure">Tipo de fallo (None si funcionó).</param>
/// <param name="HttpStatusCode">Código HTTP recibido, si aplica.</param>
public sealed record ProbeResult(
    ProbeDefinition Probe,
    bool Success,
    TimeSpan? Latency,
    string? Detail,
    FailureKind Failure = FailureKind.None,
    int? HttpStatusCode = null)
{
    public static ProbeResult Ok(ProbeDefinition probe, TimeSpan latency, string? detail = null, int? httpStatusCode = null) =>
        new(probe, true, latency, detail, FailureKind.None, httpStatusCode);

    public static ProbeResult Failed(ProbeDefinition probe, string detail, FailureKind failure = FailureKind.Other, int? httpStatusCode = null, TimeSpan? latency = null) =>
        new(probe, false, latency, detail, failure == FailureKind.None ? FailureKind.Other : failure, httpStatusCode);

    /// <summary>
    /// El equipo destino demostró estar encendido: respondió la prueba o rechazó activamente la conexión.
    /// (Un rechazo TCP lo envía el propio sistema operativo del servidor.)
    /// </summary>
    public bool ProvesHostAlive => Success || Failure is FailureKind.Refused or FailureKind.HttpStatus or FailureKind.ContentMismatch or FailureKind.Tls;
}
