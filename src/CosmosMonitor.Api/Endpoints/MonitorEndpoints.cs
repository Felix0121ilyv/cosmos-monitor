using System.Security.Claims;
using CosmosMonitor.Api.Workers;
using CosmosMonitor.Application.Alerts;
using CosmosMonitor.Application.Import;
using CosmosMonitor.Application.Monitoring;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Application.Resources;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Infrastructure.Network;
using CosmosMonitor.Infrastructure.Persistence;

namespace CosmosMonitor.Api.Endpoints;

public static class MonitorEndpoints
{
    public sealed record MuteRequest(int Minutes);
    public sealed record ImportRequest(string ApiBaseUrl, string Username, string Password, IReadOnlyList<string>? ExcludeKeys);

    public static IEndpointRouteBuilder MapMonitorEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api");

        // ---- Dashboard ----
        api.MapGet("/dashboard", (MonitoringQueries queries, CancellationToken ct) => queries.GetDashboardAsync(ct));

        // ---- Recursos ----
        var resources = api.MapGroup("/resources");

        resources.MapGet("/", async (MonitoringQueries queries, CancellationToken ct) =>
            (await queries.GetDashboardAsync(ct)).Resources);

        resources.MapGet("/{id:int}", async (int id, MonitoringQueries queries, CancellationToken ct) =>
            await queries.GetResourceDetailAsync(id, ct) is { } detail ? Results.Ok(detail) : Results.NotFound());

        resources.MapGet("/{id:int}/latency", async (int id, string? range, IMonitoringReadModel read, CancellationToken ct) =>
        {
            if (!TryParseRange(range ?? "24h", out var span))
                return Results.BadRequest(new { errors = new[] { "Rango no válido. Use 1h, 6h, 24h, 7d, 30d o 90d." } });

            return Results.Ok(await read.GetLatencySeriesAsync(id, span, ct));
        });

        var adminResources = resources.MapGroup("").RequireAuthorization("Admin");

        adminResources.MapPost("/", async (ResourceInput input, ResourceService service, CancellationToken ct) =>
        {
            var result = await service.CreateAsync(input, ct);
            return result.Succeeded
                ? Results.Created($"/api/resources/{result.Id}", new { id = result.Id })
                : Results.BadRequest(new { errors = result.Errors });
        });

        adminResources.MapPut("/{id:int}", async (int id, ResourceInput input, ResourceService service, CancellationToken ct) =>
        {
            var result = await service.UpdateAsync(id, input, ct);
            if (result is null)
                return Results.NotFound();

            return result.Succeeded ? Results.NoContent() : Results.BadRequest(new { errors = result.Errors });
        });

        // Campana: prioridad, activa/apagada, silencio y nota.
        adminResources.MapPut("/{id:int}/alerting", async (int id, AlertingInput input, ResourceService service, CancellationToken ct) =>
        {
            var result = await service.UpdateAlertingAsync(id, input, ct);
            if (result is null)
                return Results.NotFound();

            return result.Succeeded ? Results.NoContent() : Results.BadRequest(new { errors = result.Errors });
        });

        adminResources.MapDelete("/{id:int}", async (int id, ResourceService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        // ---- Líneas de tiempo (franja de pulso) ----
        api.MapGet("/timeline", async (string? range, int? resourceId, IMonitoringReadModel read, CancellationToken ct) =>
        {
            if (!TryParseRange(range ?? "6h", out var span))
                return Results.BadRequest(new { errors = new[] { "Rango no válido. Use 1h, 6h, 24h, 7d, 30d o 90d." } });

            return Results.Ok(await read.GetTimelinesAsync(span, resourceId, ct));
        });

        // ---- Alertas ----
        api.MapGet("/alerts", async (bool? activeOnly, int? take, DateTimeOffset? from, DateTimeOffset? to, int? resourceId,
            IMonitoringReadModel read, CancellationToken ct) =>
        {
            if (ValidateHistoryFilter(from, to, null) is { } error)
                return Results.BadRequest(new { errors = new[] { error } });
            return Results.Ok(await read.GetAlertsAsync(activeOnly ?? false, take ?? 100, ct, new HistoryFilter(from, to, resourceId)));
        });

        api.MapPost("/alerts/{id:long}/ack", async (long id, ClaimsPrincipal user, AlertService alerts, CancellationToken ct) =>
            await alerts.AcknowledgeAsync(id, AuthEndpoints.UserName(user), ct) is { } dto ? Results.Ok(dto) : Results.NotFound());

        // ---- Incidentes ----
        api.MapGet("/incidents", async (bool? openOnly, int? take, DateTimeOffset? from, DateTimeOffset? to, int? resourceId, int? minMinutes,
            IMonitoringReadModel read, CancellationToken ct) =>
        {
            if (ValidateHistoryFilter(from, to, minMinutes) is { } error)
                return Results.BadRequest(new { errors = new[] { error } });
            return Results.Ok(await read.GetIncidentsAsync(openOnly ?? false, take ?? 100, ct, new HistoryFilter(from, to, resourceId, minMinutes)));
        });

        // ---- Fallas breves (se recuperaron solas; bitácora de los últimos 7 días) ----
        api.MapGet("/brief-failures", async (int? take, DateTimeOffset? from, DateTimeOffset? to, int? resourceId,
            IMonitoringReadModel read, CancellationToken ct) =>
        {
            if (ValidateHistoryFilter(from, to, null) is { } error)
                return Results.BadRequest(new { errors = new[] { error } });
            return Results.Ok(await read.GetBriefFailuresAsync(take ?? 200, new HistoryFilter(from, to, resourceId), ct));
        });

        // ---- Importar y comparar con MonitoreoSIS (las credenciales NO se guardan) ----
        var import = api.MapGroup("/import/monitoreosis").RequireAuthorization("Admin");

        import.MapPost("/preview", async (ImportRequest request, MonitoreoSisImportService service, CancellationToken ct) =>
            await RunExternalAsync(() => service.PreviewAsync(ToCredentials(request), ct)));

        import.MapPost("/commit", async (ImportRequest request, MonitoreoSisImportService service, CancellationToken ct) =>
            await RunExternalAsync(() => service.CommitAsync(ToCredentials(request), request.ExcludeKeys, ct)));

        import.MapPost("/compare", async (ImportRequest request, MonitoreoSisImportService service, CancellationToken ct) =>
            await RunExternalAsync(() => service.CompareAsync(ToCredentials(request), ct)));

        // ---- Monitor ----
        api.MapPost("/monitor/run-now", (MonitoringWorker worker) =>
        {
            worker.RequestRunNow();
            return Results.Accepted();
        });

        api.MapGet("/monitor/status", (MonitoringWorker worker, MonitorPolicy policy, CheckScheduleService schedule, RecentChecksBoard recentChecks) => new
        {
            schedule = ToScheduleDto(schedule.Current),
            networkAvailable = worker.LastNetworkAvailable,
            // Falla masiva en los últimos 2 min: el problema parece ser este equipo y no se declaran caídas.
            localProblem = recentChecks.CurrentLocalProblem is { } lp ? new { failing = lp.Failing, @checked = lp.Checked } : null,
            lastCheckStartedAt = worker.LastCheckStartedAt,
            activeResources = worker.ActiveResourceCount,
            policy = new
            {
                checkIntervalSeconds = policy.CheckInterval.TotalSeconds,
                retryIntervalSeconds = policy.RetryInterval.TotalSeconds,
                failuresToConfirmDown = policy.FailuresToConfirmDown,
                successesToConfirmUp = policy.SuccessesToConfirmUp,
                slowThresholdMs = policy.SlowThreshold.TotalMilliseconds,
            },
        });

        // Cada cuánto se revisa un recurso según su prioridad (solo Administrador; se guarda en un archivo local).
        api.MapPut("/monitor/schedule", async (ScheduleRequest request, CheckScheduleService schedule, MonitoringWorker worker,
            ClaimsPrincipal user, ILogger<MonitoringWorker> logger, CancellationToken ct) =>
        {
            CheckSchedule next;
            try
            {
                next = new CheckSchedule(
                    TimeSpan.FromSeconds(request.Critical), TimeSpan.FromSeconds(request.High),
                    TimeSpan.FromSeconds(request.Medium), TimeSpan.FromSeconds(request.Low));
            }
            catch (ArgumentOutOfRangeException ex)
            {
                return Results.BadRequest(new { errors = new[] { ex.Message.Split(" (Parameter")[0] } });
            }

            await schedule.UpdateAsync(next, ct);
            worker.ApplySchedule(next);
            logger.LogInformation("{User} cambió los intervalos: crítica {C}s, alta {H}s, media {M}s, baja {L}s",
                AuthEndpoints.UserName(user), request.Critical, request.High, request.Medium, request.Low);
            return Results.Ok(ToScheduleDto(next));
        }).RequireAuthorization("Admin");

        app.MapGet("/health", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

        // ---- Red de la empresa: DNS, internet, certificados y publicación en internet (solo lectura) ----
        api.MapGet("/network/health", (NetworkHealthService health) => health.Current);

        // ---- Salud del propio Cosmos, para el indicador "En vivo" ----
        // Anónimo y el frontend lo llama SIN cookie: validar la sesión consulta la base, y este aviso
        // debe responder justamente cuando la base está caída. Solo devuelve sí/no, sin detalles.
        api.MapGet("/system/health", async (SqlConnectionFactory db, MonitoringWorker worker, TimeProvider clock, CancellationToken ct) =>
        {
            var databaseOk = true;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                await using var connection = await db.OpenAsync(timeout.Token);
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT 1";
                command.CommandTimeout = 3;
                await command.ExecuteScalarAsync(timeout.Token);
            }
            catch (Exception) when (!ct.IsCancellationRequested)
            {
                databaseOk = false;
            }

            // El ciclo late cada segundo; 30 s sin latir = detenido.
            var monitorOk = worker.LastTickAt is { } tick && clock.GetUtcNow() - tick < TimeSpan.FromSeconds(30) && !worker.LastTickFailed;
            return Results.Ok(new { database = databaseOk, monitor = monitorOk });
        }).AllowAnonymous();

        return app;
    }

    private static MonitoreoSisCredentials ToCredentials(ImportRequest r) => new(r.ApiBaseUrl, r.Username, r.Password);

    private static object ToScheduleDto(CheckSchedule s) => new
    {
        critical = s.Critical.TotalSeconds,
        high = s.High.TotalSeconds,
        medium = s.Medium.TotalSeconds,
        low = s.Low.TotalSeconds,
        optionsSeconds = CheckSchedule.OptionsSeconds,
        minSeconds = CheckSchedule.Min.TotalSeconds,
        maxSeconds = CheckSchedule.Max.TotalSeconds,
    };

    /// <summary>Errores al hablar con MonitoreoSIS se devuelven como mensaje legible (502), no como 500.</summary>
    private static async Task<IResult> RunExternalAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException or TaskCanceledException)
        {
            return Results.Json(new { errors = new[] { "MonitoreoSIS: " + ex.Message } }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    /// <summary>Acepta "1h", "6h", "24h", "7d", "30d", "90d" (y en general Nh / Nd hasta 90 días).</summary>
    /// <summary>Valida el filtro de búsqueda del historial; devuelve el mensaje de error o null.</summary>
    internal static string? ValidateHistoryFilter(DateTimeOffset? from, DateTimeOffset? to, int? minMinutes)
    {
        if (from is not null && to is not null && from >= to)
            return "La fecha \"desde\" debe ser anterior a la fecha \"hasta\".";
        if (minMinutes is < 0 or > 525_600)
            return "La duración mínima debe estar entre 0 minutos y un año.";
        return null;
    }

    internal static bool TryParseRange(string value, out TimeSpan range)
    {
        range = default;
        value = value.Trim().ToLowerInvariant();
        if (value.Length < 2 || !int.TryParse(value[..^1], out var n) || n <= 0)
            return false;

        range = value[^1] switch
        {
            'h' when n <= 24 * 90 => TimeSpan.FromHours(n),
            'd' when n <= 90 => TimeSpan.FromDays(n),
            _ => default,
        };
        return range > TimeSpan.Zero;
    }
}

/// <summary>Intervalo de revisión por prioridad, en segundos (30 a 300).</summary>
public sealed record ScheduleRequest(int Critical, int High, int Medium, int Low);
