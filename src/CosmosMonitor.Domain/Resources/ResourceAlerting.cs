using CosmosMonitor.Domain.Alerts;

namespace CosmosMonitor.Domain.Resources;

/// <summary>
/// Configuración de la campana de un recurso.
/// </summary>
/// <param name="Priority">Importancia: decide color, rapidez e insistencia del aviso.</param>
/// <param name="BellEnabled">Campana activa. Apagada = se registra todo, pero no se avisa (modo observación).</param>
/// <param name="MutedUntil">Silencio temporal (ej. mantenimiento programado).</param>
/// <param name="OnCallNote">Qué hacer si se cae; se incluye en el mensaje de la alerta.</param>
public sealed record ResourceAlerting(
    AlertPriority Priority = AlertPriority.Medium,
    bool BellEnabled = false,
    DateTimeOffset? MutedUntil = null,
    string? OnCallNote = null)
{
    public const int MaxNoteLength = 500;

    public static ResourceAlerting Default { get; } = new();

    /// <summary>Si en este momento se debe avisar de una caída.</summary>
    public bool ShouldNotify(DateTimeOffset now) => BellEnabled && (MutedUntil is null || MutedUntil <= now);

    public ResourceAlerting Validated()
    {
        if (!Enum.IsDefined(Priority))
            throw new ArgumentException("Prioridad no válida.", nameof(Priority));

        var note = string.IsNullOrWhiteSpace(OnCallNote) ? null : OnCallNote.Trim();
        if (note is { Length: > MaxNoteLength })
            throw new ArgumentException($"La nota admite como máximo {MaxNoteLength} caracteres.", nameof(OnCallNote));

        return this with { OnCallNote = note };
    }
}
