using System.Text;
using CosmosMonitor.Application.Auth;
using CosmosMonitor.Application.Import;

namespace CosmosMonitor.Api.Cli;

/// <summary>
/// Comandos de consola (se ejecutan en este equipo, sin abrir la API):
///
///   dotnet run --project src/CosmosMonitor.Api -- reset-password &lt;usuario&gt;
///   dotnet run --project src/CosmosMonitor.Api -- import-monitoreosis [--commit] [--exclude clave1,clave2]
///   dotnet run --project src/CosmosMonitor.Api -- compare-monitoreosis
///
/// Para MonitoreoSIS se usan las variables COSMOS_SIS_URL y COSMOS_SIS_USER, y la contraseña se pide por
/// consola (o COSMOS_SIS_PASSWORD si la entrada no es interactiva). Nada de eso se guarda.
/// </summary>
public static class CliCommands
{
    private static readonly string[] Commands = ["reset-password", "import-monitoreosis", "compare-monitoreosis"];

    public static bool IsCommand(string[] args) => args.Length > 0 && Commands.Contains(args[0], StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(string[] args, IServiceProvider services)
    {
        Console.OutputEncoding = Encoding.UTF8;
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        try
        {
            return args[0].ToLowerInvariant() switch
            {
                "reset-password" => await ResetPasswordAsync(args, sp.GetRequiredService<AuthService>()),
                "import-monitoreosis" => await ImportAsync(args, sp.GetRequiredService<MonitoreoSisImportService>()),
                "compare-monitoreosis" => await CompareAsync(sp.GetRequiredService<MonitoreoSisImportService>()),
                _ => 1,
            };
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine("Error: " + ex.Message);
            return 2;
        }
    }

    private static async Task<int> ResetPasswordAsync(string[] args, AuthService auth)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("Uso: reset-password <usuario>");
            return 1;
        }

        var first = ReadSecret("Nueva contraseña: ");
        var second = ReadSecret("Repítela: ");
        if (first != second)
        {
            Console.Error.WriteLine("Las contraseñas no coinciden.");
            return 1;
        }

        var result = await auth.ResetPasswordAsync(args[1], first, CancellationToken.None);
        Console.WriteLine(result.Succeeded ? "Contraseña restablecida y cuenta desbloqueada." : "Error: " + result.Error);
        return result.Succeeded ? 0 : 1;
    }

    private static async Task<int> ImportAsync(string[] args, MonitoreoSisImportService service)
    {
        var credentials = ReadSisCredentials();
        var commit = args.Contains("--commit", StringComparer.OrdinalIgnoreCase);
        var excludeIndex = Array.FindIndex(args, a => a.Equals("--exclude", StringComparison.OrdinalIgnoreCase));
        var exclude = excludeIndex >= 0 && excludeIndex + 1 < args.Length
            ? args[excludeIndex + 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [];

        var preview = await service.PreviewAsync(credentials, CancellationToken.None);
        Console.WriteLine($"Vista previa: {preview.ToCreate} nuevos · {preview.Duplicates} ya existen · {preview.Skipped} se omiten");
        Console.WriteLine();
        foreach (var item in preview.Items.OrderBy(i => i.Kind).ThenBy(i => i.ParentName).ThenBy(i => i.Name))
        {
            var mark = exclude.Contains(item.Key, StringComparer.OrdinalIgnoreCase) ? "EXCLUIDO" : item.Action;
            Console.WriteLine($"[{mark,-9}] {item.Kind,-8} {item.Name}");
            Console.WriteLine($"            host: {item.Host}{(item.ParentName is null ? "" : $" · servidor: {item.ParentName}")} · pruebas: {string.Join(", ", item.Probes)}");
            if (item.Note is not null)
                Console.WriteLine($"            nota: {item.Note}");
            Console.WriteLine($"            clave: {item.Key}");
        }

        if (!commit)
        {
            Console.WriteLine();
            Console.WriteLine("Solo vista previa. Para importar, repetir con --commit (y --exclude claves si hace falta).");
            return 0;
        }

        var result = await service.CommitAsync(credentials, exclude, CancellationToken.None);
        Console.WriteLine();
        Console.WriteLine($"Importación: {result.Created} creados, {result.Skipped} omitidos.");
        foreach (var error in result.Errors)
            Console.WriteLine("  Error: " + error);
        return result.Errors.Count == 0 ? 0 : 1;
    }

    private static async Task<int> CompareAsync(MonitoreoSisImportService service)
    {
        var report = await service.CompareAsync(ReadSisCredentials(), CancellationToken.None);
        Console.WriteLine($"Comparación {report.GeneratedAt.ToLocalTime():dd/MM HH:mm}: {report.Agree} coinciden · {report.Disagree} difieren (de {report.Total})");
        Console.WriteLine();
        foreach (var row in report.Rows.OrderBy(r => r.Agree).ThenBy(r => r.Kind).ThenBy(r => r.Name))
        {
            Console.WriteLine($"{(row.Agree ? "  =" : "  ≠")} {row.Kind,-8} {row.Name}");
            Console.WriteLine($"      MonitoreoSIS: {row.MonitoreoSis}{(row.MonitoreoSisDetail is null ? "" : $" ({row.MonitoreoSisDetail})")}");
            Console.WriteLine($"      Cosmos:       {row.Cosmos}{(row.CosmosDiagnosis is null ? "" : $" — {row.CosmosDiagnosis}")}");
            if (!row.Agree && row.Verdict is not null)
                Console.WriteLine($"      ➜ {row.Verdict}");
        }
        return 0;
    }

    private static MonitoreoSisCredentials ReadSisCredentials()
    {
        var url = Environment.GetEnvironmentVariable("COSMOS_SIS_URL");
        if (string.IsNullOrWhiteSpace(url))
        {
            Console.Write("Dirección de la API de MonitoreoSIS (ej. http://servidor:8083): ");
            url = Console.ReadLine()?.Trim() ?? "";
        }
        var user = Environment.GetEnvironmentVariable("COSMOS_SIS_USER") ?? "admin";
        var password = Environment.GetEnvironmentVariable("COSMOS_SIS_PASSWORD");

        if (string.IsNullOrEmpty(password))
            password = ReadSecret($"Contraseña de MonitoreoSIS para '{user}': ");

        return new MonitoreoSisCredentials(url, user, password);
    }

    /// <summary>Lee una contraseña sin mostrarla en pantalla.</summary>
    private static string ReadSecret(string prompt)
    {
        Console.Write(prompt);
        if (Console.IsInputRedirected)
        {
            var line = Console.ReadLine() ?? "";
            Console.WriteLine();
            return line;
        }

        var buffer = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
                break;
            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                    buffer.Length--;
                continue;
            }
            if (!char.IsControl(key.KeyChar))
                buffer.Append(key.KeyChar);
        }
        Console.WriteLine();
        return buffer.ToString();
    }
}
