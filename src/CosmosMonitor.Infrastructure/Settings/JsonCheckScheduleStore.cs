using System.Text.Json;
using CosmosMonitor.Application.Monitoring;
using CosmosMonitor.Domain.Monitoring;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure.Settings;

/// <summary>
/// Guarda los intervalos de revisión en un archivo JSON de este equipo
/// (por defecto %LOCALAPPDATA%\CosmosMonitor\settings.json), fuera de la carpeta del código:
/// no termina en GitHub y no requiere tablas nuevas en la base de datos.
/// </summary>
public sealed class JsonCheckScheduleStore(IOptions<CosmosMonitorOptions> options) : ICheckScheduleStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly SemaphoreSlim _lock = new(1, 1);

    private string FilePath
    {
        get
        {
            var dir = string.IsNullOrWhiteSpace(options.Value.SettingsDirectory)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CosmosMonitor")
                : options.Value.SettingsDirectory;
            return Path.Combine(dir, "settings.json");
        }
    }

    public CheckSchedule? Load()
    {
        var path = FilePath;
        if (!File.Exists(path))
            return null;

        var file = JsonSerializer.Deserialize<SettingsFile>(File.ReadAllText(path), Json);
        var s = file?.CheckIntervalsSeconds;
        if (s is null)
            return null;

        // El constructor valida los límites (30 s a 5 min): un valor editado a mano fuera de rango lanza y se ignora.
        return new CheckSchedule(TimeSpan.FromSeconds(s.Critical), TimeSpan.FromSeconds(s.High), TimeSpan.FromSeconds(s.Medium), TimeSpan.FromSeconds(s.Low));
    }

    public async Task SaveAsync(CheckSchedule schedule, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var path = FilePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var file = new SettingsFile
            {
                CheckIntervalsSeconds = new IntervalsSeconds
                {
                    Critical = (int)schedule.Critical.TotalSeconds,
                    High = (int)schedule.High.TotalSeconds,
                    Medium = (int)schedule.Medium.TotalSeconds,
                    Low = (int)schedule.Low.TotalSeconds,
                },
            };

            // Escritura segura: primero a un temporal y luego se reemplaza (nunca queda un archivo a medias).
            var temp = path + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(file, Json), cancellationToken);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            _lock.Release();
        }
    }

    private sealed class SettingsFile
    {
        public IntervalsSeconds? CheckIntervalsSeconds { get; set; }
    }

    private sealed class IntervalsSeconds
    {
        public int Critical { get; set; }
        public int High { get; set; }
        public int Medium { get; set; }
        public int Low { get; set; }
    }
}
