namespace CosmosMonitor.Domain.Probes;

/// <summary>
/// Tipos de prueba permitidos. Todas son pasivas: no instalan nada ni cambian nada en el destino.
/// </summary>
public enum ProbeKind
{
    /// <summary>Ping (ICMP echo).</summary>
    Icmp = 1,

    /// <summary>Abrir y cerrar una conexión TCP a un puerto declarado (sin enviar datos).</summary>
    Tcp = 2,

    /// <summary>Petición HTTP GET a una URL y comparación del código de respuesta.</summary>
    Http = 3,
}
