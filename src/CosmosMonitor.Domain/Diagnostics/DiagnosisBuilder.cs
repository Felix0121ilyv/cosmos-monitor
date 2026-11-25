using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Probes;
using CosmosMonitor.Domain.Resources;

namespace CosmosMonitor.Domain.Diagnostics;

/// <summary>
/// Diagnóstico por capas: combina el estado del servidor (equipo) con el de sus sitios y bases
/// para decir qué está activo, qué no, y la causa probable.
/// </summary>
public static class DiagnosisBuilder
{
    public static Diagnosis Build(ResourceSnapshot resource, IReadOnlyCollection<ResourceSnapshot> all, TimeSpan slowThreshold)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(all);

        if (!resource.IsActive)
            return BuildPaused(resource, all);

        if (resource.Status == HealthStatus.Pending)
            return new(DiagnosisLevel.Unknown, "Aún no verificado", [], [], null);

        return resource.Kind == ResourceKind.Server
            ? BuildServer(resource, all, slowThreshold)
            : WithDependency(BuildService(resource, all, slowThreshold), resource, all);
    }

    // ------------------------------------------------------------------ En pausa (incluye "permiso pendiente")

    /// <summary>
    /// Un recurso en pausa no se contacta, pero si otros dependen de él se puede DEDUCIR su estado:
    /// si la app que lo usa responde, la dependencia está funcionando.
    /// </summary>
    private static Diagnosis BuildPaused(ResourceSnapshot paused, IReadOnlyCollection<ResourceSnapshot> all)
    {
        var headline = paused.PendingPermission
            ? "En pausa con permiso pendiente (servicio en la nube, no se contacta)"
            : "En pausa: no se está vigilando";

        var dependents = all.Where(d => d.DependsOnId == paused.Id && d.IsActive && d.Status != HealthStatus.Pending).ToList();
        if (dependents.Count == 0)
            return new(DiagnosisLevel.Unknown, headline, [], [], null);

        var up = dependents.Where(d => d.IsHealthy).ToList();
        var down = dependents.Where(d => d.IsDown).ToList();
        var happened = down.Select(d => $"{d.Name} está caído; podría deberse a esta dependencia").ToList();
        var notHappened = up.Select(d => $"{d.Name} responde, así que esta dependencia está funcionando").ToList();

        if (down.Count > 0)
            return new(DiagnosisLevel.Warning, headline + "; uno de los sistemas que la usan está fallando", happened, notHappened,
                $"No se puede confirmar directamente. Si {Names(down)} falla por su base de datos, la causa estaría aquí.");

        if (up.Count > 0)
            return new(DiagnosisLevel.Info, headline + $"; funciona, según {Names(up)}, que responde", happened, notHappened, null);

        return new(DiagnosisLevel.Unknown, headline, happened, notHappened, null);
    }

    /// <summary>Agrega al diagnóstico de un sitio lo que se sabe de su dependencia (ej. su base de datos).</summary>
    private static Diagnosis WithDependency(Diagnosis diagnosis, ResourceSnapshot service, IReadOnlyCollection<ResourceSnapshot> all)
    {
        if (service.DependsOnId is not { } depId || all.FirstOrDefault(d => d.Id == depId) is not { } dep)
            return diagnosis;

        var happened = diagnosis.Happened.ToList();
        var notHappened = diagnosis.NotHappened.ToList();
        var cause = diagnosis.LikelyCause;
        var notWatched = !dep.IsActive || dep.Status == HealthStatus.Pending;

        if (service.IsHealthy)
        {
            if (notWatched)
                notHappened.Add($"Su dependencia {dep.Name} está funcionando (se deduce porque este recurso responde)");
            else if (dep.IsDown)
                happened.Add($"Su dependencia {dep.Name} aparece caída, aunque este recurso responde");
        }
        else if (service.IsDown)
        {
            if (dep.IsDown)
            {
                happened.Add($"Su dependencia {dep.Name} también está caída");
                cause = $"Probablemente la caída de {dep.Name}. " + cause;
            }
            else if (notWatched)
            {
                cause += $" También puede ser su dependencia {dep.Name}, que no se vigila directamente" +
                         (dep.PendingPermission ? " (permiso pendiente)." : ".");
            }
            else if (dep.IsHealthy)
            {
                notHappened.Add($"Su dependencia {dep.Name} responde");
            }
        }

        return diagnosis with { Happened = happened, NotHappened = notHappened, LikelyCause = cause };
    }

    // ------------------------------------------------------------------ Servidor

    private static Diagnosis BuildServer(ResourceSnapshot server, IReadOnlyCollection<ResourceSnapshot> all, TimeSpan slowThreshold)
    {
        var children = all.Where(c => c.ParentId == server.Id && c.IsActive).ToList();
        var downChildren = children.Where(c => c.IsDown).ToList();
        var happened = new List<string>();
        var notHappened = new List<string>();

        switch (server.Status)
        {
            case HealthStatus.Suspect:
                return new(DiagnosisLevel.Info, "Verificando: falló la última prueba, confirmando antes de alertar…",
                    FailedLines(server), [], null);

            case HealthStatus.Recovering:
                return new(DiagnosisLevel.Info, "Volvió a responder; confirmando la recuperación…", [], SuccessLines(server), null);

            case HealthStatus.Down:
            {
                happened.AddRange(FailedLines(server));
                if (children.Count > 0)
                    happened.Add($"Afecta a {Plural(children.Count, "recurso", "recursos")} alojados: {Names(children)}");

                return new(DiagnosisLevel.Problem, "El servidor no responde por ninguna vía", happened, notHappened, ServerDownCause(server));
            }
        }

        // En línea (Up / Slow).
        var level = DiagnosisLevel.Ok;
        var successes = server.LastProbes.Where(p => p.Success).ToList();
        var ping = server.LastProbes.FirstOrDefault(p => p.Kind == ProbeKind.Icmp);
        string headline;
        string? cause = null;

        if (successes.Count == 0)
        {
            // Solo hubo rechazos: el equipo está encendido pero no atiende en los puertos probados.
            headline = "Encendido, pero rechaza las conexiones en los puertos probados";
            happened.AddRange(FailedLines(server));
            cause = "El equipo responde, pero los servicios probados están detenidos o sus puertos cerrados.";
            level = DiagnosisLevel.Warning;
        }
        else if (ping is { Success: false })
        {
            headline = "En línea, con el ping bloqueado";
            notHappened.Add($"No es una caída: responde por {string.Join(", ", successes.Select(s => s.Label))}");
            cause = "El firewall del equipo bloquea el ping (ICMP). Por eso otros monitores lo marcan como caído.";
            level = DiagnosisLevel.Warning;
        }
        else
        {
            headline = server.Status == HealthStatus.Slow
                ? $"En línea, pero lento ({Ms(server.LatencyMs)}; umbral {slowThreshold.TotalMilliseconds:0} ms)"
                : $"En línea ({Ms(server.LatencyMs)})";
            if (server.Status == HealthStatus.Slow)
                level = DiagnosisLevel.Warning;
        }

        if (downChildren.Count > 0)
        {
            // El titular debe explicar por qué un servidor "en línea" pide atención.
            if (level == DiagnosisLevel.Ok)
                headline = downChildren.Count == 1
                    ? $"En línea, pero {downChildren[0].Name} está caído"
                    : $"En línea, pero {downChildren.Count} de sus recursos están caídos";

            happened.Add($"{downChildren.Count} de {children.Count} recursos alojados con problemas: {Names(downChildren)}");
            notHappened.Add("El servidor en sí sigue en línea");
            level = DiagnosisLevel.Warning;
        }
        else if (children.Count > 0 && children.All(c => c.IsHealthy))
        {
            notHappened.Add($"Sus {Plural(children.Count, "recurso", "recursos")} responden");
        }

        return new(level, headline, happened, notHappened, cause);
    }

    private static string ServerDownCause(ResourceSnapshot server)
    {
        var failures = server.LastProbes.Where(p => !p.Success).Select(p => p.Failure).ToList();

        if (failures.Count > 0 && failures.All(f => f == FailureKind.Dns))
            return "El nombre del equipo no se resuelve (DNS). Revisa el nombre o usa la IP.";

        if (failures.Any(f => f == FailureKind.Unreachable))
            return "No hay ruta de red hacia el equipo (red caída o VLAN/rutas cambiadas).";

        return "Equipo apagado, desconectado de la red o un firewall descarta todo el tráfico.";
    }

    // ------------------------------------------------------------------ Sitio / base de datos

    private static Diagnosis BuildService(ResourceSnapshot service, IReadOnlyCollection<ResourceSnapshot> all, TimeSpan slowThreshold)
    {
        var parent = service.ParentId is { } pid ? all.FirstOrDefault(p => p.Id == pid) : null;
        var noun = Noun(service.Kind);
        var happened = new List<string>();
        var notHappened = new List<string>();

        switch (service.Status)
        {
            case HealthStatus.Suspect:
                return new(DiagnosisLevel.Info, "Verificando: falló la última prueba, confirmando antes de alertar…", FailedLines(service), [], null);

            case HealthStatus.Recovering:
                return new(DiagnosisLevel.Info, "Volvió a responder; confirmando la recuperación…", [], SuccessLines(service), null);

            case HealthStatus.Down:
            {
                var failed = service.LastProbes.FirstOrDefault(p => !p.Success);
                happened.AddRange(FailedLines(service));

                if (parent is null)
                {
                    // Si llegó una respuesta (código HTTP, TLS, contenido), el destino está vivo: el problema es de la aplicación.
                    var responded = failed?.Failure is FailureKind.HttpStatus or FailureKind.ContentMismatch or FailureKind.Tls;
                    var headline = responded ? $"El {noun} responde, pero con error" : $"El {noun} no responde";
                    return new(DiagnosisLevel.Problem, headline, happened, notHappened, ServiceCause(failed, service.Kind));
                }

                if (parent.IsDown)
                {
                    happened.Add($"Su servidor {parent.Name} tampoco responde");
                    return new(DiagnosisLevel.Problem, $"Caído porque su servidor {parent.Name} no responde", happened, notHappened,
                        $"Caída del servidor {parent.Name}; el {noun} volverá cuando vuelva el servidor.");
                }

                if (parent.IsConfirming)
                    return new(DiagnosisLevel.Problem, $"El {noun} no responde; verificando su servidor {parent.Name}…", happened, notHappened, ServiceCause(failed, service.Kind));

                // El servidor está bien: el problema es del sitio/servicio.
                notHappened.Add($"El servidor {parent.Name} sigue en línea");

                var siblings = all.Where(s => s.ParentId == parent.Id && s.Id != service.Id && s.IsActive).ToList();
                var siblingsUp = siblings.Where(s => s.IsHealthy).ToList();
                var siblingsDown = siblings.Where(s => s.IsDown).ToList();

                if (siblingsUp.Count > 0)
                    notHappened.Add(siblingsUp.Count == 1
                        ? $"El otro recurso de {parent.Name} responde"
                        : $"Los otros {siblingsUp.Count} recursos de {parent.Name} responden");
                if (siblingsDown.Count > 0)
                    happened.Add($"También fallan en {parent.Name}: {Names(siblingsDown)}");

                var cause = ServiceCause(failed, service.Kind);
                if (siblingsDown.Count > 0 && service.Kind == ResourceKind.Website)
                    cause += " Como fallan varios sitios del mismo servidor, revisa el servicio IIS completo.";

                return new(DiagnosisLevel.Problem, $"El {noun} está caído; el servidor {parent.Name} sigue en línea", happened, notHappened, cause);
            }
        }

        // En línea (Up / Slow).
        if (parent is { IsDown: true })
        {
            notHappened.Add($"El {noun} responde ({Ms(service.LatencyMs)})");
            happened.Add($"Su servidor {parent.Name} no responde a las pruebas");
            return new(DiagnosisLevel.Warning, $"Responde, aunque su servidor {parent.Name} no", happened, notHappened,
                $"Puede que el {noun} esté alojado en otro equipo, o que {parent.Name} solo bloquee las pruebas.");
        }

        if (service.Status == HealthStatus.Slow)
        {
            return new(DiagnosisLevel.Warning, $"En línea, pero lento ({Ms(service.LatencyMs)}; umbral {slowThreshold.TotalMilliseconds:0} ms)",
                [], parent is null ? [] : [$"El servidor {parent.Name} está en línea"], "La aplicación tarda en responder: carga alta, base de datos lenta o red saturada.");
        }

        return new(DiagnosisLevel.Ok, $"En línea ({Ms(service.LatencyMs)})", [], [], null);
    }

    private static string ServiceCause(ProbeOutcome? failed, ResourceKind kind)
    {
        if (failed is null)
            return "Sin detalle del fallo.";

        return failed.Failure switch
        {
            FailureKind.Timeout => "No contesta a tiempo: la aplicación puede estar colgada o sobrecargada, o un firewall bloquea el acceso.",
            FailureKind.Refused when kind == ResourceKind.Database => "SQL Server está detenido o cambió de puerto.",
            FailureKind.Refused => "El servicio está detenido o el puerto está cerrado (sitio o IIS detenido).",
            FailureKind.Dns => "El nombre no se resuelve: problema de DNS o el nombre cambió.",
            FailureKind.Unreachable => "No hay ruta de red hacia el destino.",
            FailureKind.Tls => "Certificado vencido, no confiable o sin asignar en ese puerto, o versión de TLS incompatible.",
            FailureKind.ContentMismatch => "La página carga, pero no muestra el contenido esperado (posible página de error).",
            FailureKind.HttpStatus => HttpCause(failed.HttpStatusCode),
            _ => "Error no clasificado: " + (failed.Detail ?? "sin detalle"),
        };
    }

    private static string HttpCause(int? code) => code switch
    {
        503 => "Servicio no disponible (503): el app pool está detenido o sobrecargado.",
        502 or 504 => $"Error de puerta de enlace ({code}): el servidor de aplicación detrás del proxy no responde.",
        >= 500 => $"Error interno de la aplicación ({code}).",
        404 => "La ruta ya no existe (404): la URL cambió o se borró la publicación.",
        401 or 403 => $"La página pide autenticación o niega el acceso ({code}).",
        429 => "El sitio está limitando las peticiones (429): responde, pero pide ir más despacio.",
        // Códigos 4xx no estándar (ej. 470) los usan los firewalls web para rechazar clientes que no son navegadores.
        >= 400 and < 500 => $"El sitio responde, pero rechazó la petición con un código no habitual ({code}); " +
                            "suele ser un firewall web (WAF) que bloquea a este monitor. Probablemente NO es una caída: " +
                            "pide que permitan al monitor o cambia la prueba a una conexión TCP al puerto 443.",
        { } c => $"Respondió con un código inesperado ({c}).",
        null => "Respondió con un código inesperado.",
    };

    // ------------------------------------------------------------------ utilidades

    private static List<string> FailedLines(ResourceSnapshot r) =>
        r.LastProbes.Where(p => !p.Success)
            .Select(p => $"{p.Label}: {(string.IsNullOrWhiteSpace(p.Detail) ? "falló" : p.Detail)}")
            .ToList();

    private static List<string> SuccessLines(ResourceSnapshot r) =>
        r.LastProbes.Where(p => p.Success).Select(p => $"{p.Label} responde ({Ms(p.LatencyMs)})").ToList();

    private static string Noun(ResourceKind kind) => kind switch
    {
        ResourceKind.Website => "sitio",
        ResourceKind.Database => "servicio de base de datos",
        _ => "recurso",
    };

    private static string Names(IEnumerable<ResourceSnapshot> items)
    {
        var names = items.Select(i => i.Name).ToList();
        return names.Count <= 5 ? string.Join(", ", names) : string.Join(", ", names.Take(5)) + $" y {names.Count - 5} más";
    }

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    private static string Ms(double? ms) => ms is null ? "sin latencia" : $"{Math.Round(ms.Value)} ms";
}
