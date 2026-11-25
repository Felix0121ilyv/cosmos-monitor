namespace CosmosMonitor.Domain.Alerts;

/// <summary>
/// Qué hace una alerta según la prioridad del recurso.
/// </summary>
/// <param name="Color">Color con el que se muestra.</param>
/// <param name="AlertAfter">Cuánto tiempo debe llevar caído (desde el primer fallo) antes de avisar.</param>
/// <param name="DesktopNotification">Mostrar notificación de Windows/navegador.</param>
/// <param name="Sound">Reproducir sonido.</param>
/// <param name="RepeatUntilAcknowledged">Repetir el aviso hasta que se pulse "Enterado".</param>
public sealed record AlertPolicy(
    AlertColor Color,
    TimeSpan AlertAfter,
    bool DesktopNotification,
    bool Sound,
    bool RepeatUntilAcknowledged)
{
    /// <summary>
    /// Baja → amarillo, solo panel, tras 5 min · Media → naranja, notificación, tras 2 min ·
    /// Alta → rojo, notificación y sonido, tras 30 s · Crítica → rojo intenso, insiste hasta "Enterado", tras 15 s.
    /// </summary>
    public static AlertPolicy For(AlertPriority priority) => priority switch
    {
        AlertPriority.Low => new(AlertColor.Yellow, TimeSpan.FromMinutes(5), false, false, false),
        AlertPriority.Medium => new(AlertColor.Orange, TimeSpan.FromMinutes(2), true, false, false),
        AlertPriority.High => new(AlertColor.Red, TimeSpan.FromSeconds(30), true, true, false),
        AlertPriority.Critical => new(AlertColor.DarkRed, TimeSpan.FromSeconds(15), true, true, true),
        _ => throw new ArgumentOutOfRangeException(nameof(priority)),
    };
}
