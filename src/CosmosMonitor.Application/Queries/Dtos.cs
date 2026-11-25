namespace CosmosMonitor.Application.Queries;

// Modelos de lectura para la API y el frontend. Los enums viajan como texto para que el frontend no dependa de números.

/// <summary>Una prueba tal como la ve el frontend.</summary>
public sealed record ProbeDto(string Kind, int? Port, string? Url, int? ExpectedStatusCode, string? ExpectedContent, bool IsCritical, double TimeoutSeconds, string Label);

/// <summary>Resultado de una prueba en la última verificación.</summary>
public sealed record ProbeOutcomeDto(string Kind, string Label, bool Success, string Failure, string? Detail, double? LatencyMs, int? HttpStatusCode);

/// <summary>Explicación del estado: qué pasó, qué no pasó y causa probable.</summary>
public sealed record DiagnosisDto(string Level, string Headline, IReadOnlyList<string> Happened, IReadOnlyList<string> NotHappened, string? LikelyCause);

/// <summary>Recurso con su estado actual (tarjeta del dashboard).</summary>
public sealed record ResourceStatusDto(
    int Id,
    string Name,
    string Host,
    string Kind,
    string? Group,
    bool IsActive,
    string Status,
    DateTimeOffset StatusSince,
    DateTimeOffset? LastCheckedAt,
    double? LastLatencyMs,
    string? LastSummary,
    IReadOnlyList<ProbeDto> Probes,
    int? ParentId,
    string? ParentName,
    string Priority,
    bool BellEnabled,
    DateTimeOffset? MutedUntil,
    string? OnCallNote,
    IReadOnlyList<ProbeOutcomeDto> LastProbes,
    int? DependsOnId = null,
    string? DependsOnName = null,
    bool PendingPermission = false,
    DiagnosisDto? Diagnosis = null);

/// <summary>Resumen del dashboard.</summary>
public sealed record DashboardDto(
    DateTimeOffset GeneratedAt,
    int Total,
    int Up,
    int Slow,
    int Down,
    int Confirming,
    int Pending,
    int Paused,
    double? Availability24h,
    int OpenIncidents,
    int ActiveAlerts,
    int UnacknowledgedAlerts,
    IReadOnlyList<ResourceStatusDto> Resources);

/// <summary>Una verificación guardada (detalle de un recurso).</summary>
public sealed record CheckDto(DateTimeOffset CheckedAt, string Outcome, double? LatencyMs, string Summary);

/// <summary>Punto de la serie de latencia. Para rangos largos es un promedio por hora.</summary>
public sealed record LatencyPointDto(DateTimeOffset At, double? AvgMs, double? MaxMs, int Checks, int Failures);

/// <summary>Disponibilidad en distintos rangos (null si no hay datos).</summary>
public sealed record AvailabilityDto(double? Last24h, double? Last7d, double? Last30d);

/// <summary>
/// Caída confirmada (bitácora). ResourceId es null si el recurso se borró del inventario:
/// el registro se conserva con el nombre y la dirección que tenía.
/// </summary>
public sealed record IncidentDto(
    long Id,
    int? ResourceId,
    string ResourceName,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    double DurationSeconds,
    string Cause,
    bool IsOpen,
    string? ResourceHost = null,
    string? RecoverySummary = null,
    bool ResourceDeleted = false);

/// <summary>
/// Falla breve: falló una o más veces seguidas y se recuperó sola antes de confirmarse como caída.
/// Se deduce de los chequeos guardados (se conservan 7 días).
/// </summary>
public sealed record BriefFailureDto(
    int ResourceId,
    string ResourceName,
    string ResourceHost,
    DateTimeOffset StartedAt,
    DateTimeOffset RecoveredAt,
    double DurationSeconds,
    int Failures,
    string Cause,
    string RecoverySummary);

/// <summary>Alerta para el centro de alertas y los avisos.</summary>
public sealed record AlertDto(
    long Id,
    int ResourceId,
    string ResourceName,
    long IncidentId,
    string Priority,
    string Color,
    string Title,
    string Message,
    DateTimeOffset CreatedAt,
    DateTimeOffset? AcknowledgedAt,
    string? AcknowledgedBy,
    DateTimeOffset? ResolvedAt,
    bool DesktopNotification,
    bool Sound,
    bool RepeatUntilAcknowledged);

/// <summary>Intervalo en que un recurso estuvo caído (caída confirmada).</summary>
public sealed record DownIntervalDto(DateTimeOffset Start, DateTimeOffset? End);

/// <summary>
/// Línea de tiempo de un recurso en un rango: desde cuándo se observa y en qué intervalos estuvo caído.
/// El resto del tiempo observado estuvo en línea.
/// </summary>
public sealed record TimelineDto(int ResourceId, DateTimeOffset From, DateTimeOffset To, DateTimeOffset? ObservedFrom, IReadOnlyList<DownIntervalDto> Down);

/// <summary>Detalle completo de un recurso.</summary>
public sealed record ResourceDetailDto(
    ResourceStatusDto Resource,
    AvailabilityDto Availability,
    IReadOnlyList<CheckDto> RecentChecks,
    IReadOnlyList<IncidentDto> Incidents,
    IReadOnlyList<AlertDto> Alerts,
    IReadOnlyList<ResourceStatusDto> Children);
