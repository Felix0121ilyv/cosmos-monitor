using CosmosMonitor.Domain.Alerts;

namespace CosmosMonitor.Domain.Monitoring;

/// <summary>
/// Cada cuánto se revisa un recurso en estado normal, según su prioridad.
/// Lo elige el administrador en Ajustes. Los límites están aquí, en el dominio, para que nunca se pueda
/// poner algo que cargue a los servidores (menos de 30 s) ni que deje un recurso sin vigilar (más de 5 min).
/// Los reintentos al detectar una falla NO dependen de esto: siguen cada pocos segundos.
/// </summary>
public sealed record CheckSchedule
{
    public static readonly TimeSpan Min = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan Max = TimeSpan.FromMinutes(5);

    /// <summary>Valores que se ofrecen en el selector (en segundos).</summary>
    public static readonly IReadOnlyList<int> OptionsSeconds = [30, 60, 120, 180, 240, 300];

    public TimeSpan Critical { get; }
    public TimeSpan High { get; }
    public TimeSpan Medium { get; }
    public TimeSpan Low { get; }

    public CheckSchedule(TimeSpan critical, TimeSpan high, TimeSpan medium, TimeSpan low)
    {
        Critical = Validate(critical, "Crítica");
        High = Validate(high, "Alta");
        Medium = Validate(medium, "Media");
        Low = Validate(low, "Baja");
    }

    /// <summary>El mismo intervalo para todas las prioridades (ajustado a los límites).</summary>
    public static CheckSchedule Uniform(TimeSpan interval)
    {
        var value = interval < Min ? Min : interval > Max ? Max : interval;
        return new CheckSchedule(value, value, value, value);
    }

    public TimeSpan For(AlertPriority priority) => priority switch
    {
        AlertPriority.Critical => Critical,
        AlertPriority.High => High,
        AlertPriority.Low => Low,
        _ => Medium,
    };

    private static TimeSpan Validate(TimeSpan value, string label)
    {
        if (value < Min || value > Max)
            throw new ArgumentOutOfRangeException(nameof(value),
                $"Prioridad {label}: el intervalo debe estar entre {Min.TotalSeconds:0} segundos y {Max.TotalMinutes:0} minutos.");
        return value;
    }
}
