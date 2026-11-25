namespace CosmosMonitor.Infrastructure;

/// <summary>Configuración de infraestructura (sección "CosmosMonitor" de appsettings).</summary>
public sealed class CosmosMonitorOptions
{
    public const string SectionName = "CosmosMonitor";

    /// <summary>Puerto de la API. Siempre escucha solo en 127.0.0.1 (nadie más en la red puede entrar).</summary>
    public int Port { get; set; } = 5080;

    /// <summary>Orígenes permitidos por CORS mientras se desarrolla el frontend con Vite.</summary>
    public List<string> DevCorsOrigins { get; set; } = [];

    /// <summary>
    /// Cadena de conexión al SQL Server LOCAL (base CosmosMonitorDB, autenticación de Windows).
    /// El inventario vive en la base, no en el repositorio, así que nunca termina en GitHub.
    /// </summary>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// Candado: por defecto solo se permite un SQL Server de este mismo equipo.
    /// Activarlo únicamente si en el futuro hay permiso para usar un servidor.
    /// </summary>
    public bool AllowRemoteDatabase { get; set; }

    /// <summary>
    /// Hosts para comprobar la red de este equipo. Vacío = la puerta de enlace detectada automáticamente.
    /// </summary>
    public List<string> SelfCheckHosts { get; set; } = [];

    /// <summary>
    /// Servicios en la nube que SÍ se pueden contactar (ej. "miservidor.database.windows.net").
    /// Vacío por defecto: nada en la nube se contacta. Agregar un nombre aquí solo cuando haya permiso.
    /// </summary>
    public List<string> AllowedCloudHosts { get; set; } = [];

    /// <summary>Máximo de recursos verificándose a la vez (protege a la red y a los servidores).</summary>
    public int MaxConcurrentChecks { get; set; } = 4;

    /// <summary>
    /// Aceptar certificados HTTPS no confiables (comunes en sitios internos).
    /// Solo afecta a la prueba HTTP, que no envía credenciales ni datos.
    /// </summary>
    public bool AcceptInvalidCertificates { get; set; } = true;

    /// <summary>Usar el proxy del sistema para las pruebas HTTP.</summary>
    public bool UseSystemProxy { get; set; } = true;

    /// <summary>Días que se guarda el detalle de cada verificación.</summary>
    public int RawRetentionDays { get; set; } = 7;

    /// <summary>Días que se guardan los resúmenes por hora y los incidentes cerrados.</summary>
    public int HourlyRetentionDays { get; set; } = 90;

    /// <summary>
    /// Carpeta del archivo settings.json con los intervalos elegidos en Ajustes.
    /// Vacío = %LOCALAPPDATA%\CosmosMonitor (fuera de la carpeta del código).
    /// </summary>
    public string? SettingsDirectory { get; set; }

    /// <summary>Vigilancia de la red de la empresa: DNS, internet, publicación en internet y certificados.</summary>
    public NetworkHealthOptions Network { get; set; } = new();
}

/// <summary>Sección "CosmosMonitor:Network".</summary>
public sealed class NetworkHealthOptions
{
    /// <summary>Apagar toda la vigilancia de red (DNS, internet, certificados).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>DNS internos a vigilar. Vacío = los que usa este equipo (detectados solos).</summary>
    public List<string> InternalDnsServers { get; set; } = [];

    /// <summary>Nombre que se pregunta al DNS interno. Vacío = el dominio de este equipo.</summary>
    public string? InternalDnsTestName { get; set; }

    /// <summary>
    /// DNS públicos (con permiso del usuario, 20-nov) para saber si hay internet y si un sitio existe en internet.
    /// Solo se les pregunta por nombres; no se envía nada más. Vacío = no se contacta nada externo.
    /// </summary>
    public List<string> PublicDnsServers { get; set; } = [];

    /// <summary>Nombre que se pregunta a los DNS públicos para saber si hay internet (reservado para pruebas).</summary>
    public string InternetTestName { get; set; } = "example.com";

    /// <summary>Cada cuánto se revisan DNS e internet.</summary>
    public int CheckIntervalSeconds { get; set; } = 30;

    /// <summary>Revisiones seguidas que deben fallar para avisar (evita falsas alarmas).</summary>
    public int FailuresToConfirm { get; set; } = 2;

    /// <summary>Cada cuánto se leen los certificados y la publicación en internet (cambian poco).</summary>
    public int SlowCheckMinutes { get; set; } = 60;

    /// <summary>Avisar cuando falten estos días (o menos) para que venza un certificado.</summary>
    public int CertificateWarningDays { get; set; } = 30;

    /// <summary>Aviso urgente cuando falten estos días (o menos).</summary>
    public int CertificateCriticalDays { get; set; } = 7;
}
