namespace CosmosMonitor.Domain.Probes;

/// <summary>
/// Por qué falló una prueba. Permite explicar en palabras "qué pasó" y sugerir la causa probable.
/// </summary>
public enum FailureKind
{
    /// <summary>No falló.</summary>
    None = 0,

    /// <summary>No respondió dentro del tiempo límite (equipo apagado, red caída o firewall que descarta).</summary>
    Timeout = 1,

    /// <summary>
    /// El equipo respondió rechazando la conexión: está ENCENDIDO, pero ese puerto/servicio no atiende.
    /// </summary>
    Refused = 2,

    /// <summary>El nombre no se pudo resolver por DNS.</summary>
    Dns = 3,

    /// <summary>Host o red inalcanzable (sin ruta).</summary>
    Unreachable = 4,

    /// <summary>Error de certificado o de negociación TLS/SSL.</summary>
    Tls = 5,

    /// <summary>La aplicación respondió con un código HTTP distinto del esperado.</summary>
    HttpStatus = 6,

    /// <summary>La página respondió, pero no contiene el texto esperado.</summary>
    ContentMismatch = 7,

    /// <summary>Otro error.</summary>
    Other = 99,
}
