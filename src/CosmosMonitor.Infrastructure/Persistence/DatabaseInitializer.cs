using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Infrastructure.Persistence;

/// <summary>
/// Crea la base CosmosMonitorDB (si no existe) y aplica los scripts de Persistence/Scripts en orden.
/// Solo crea objetos propios; no toca ninguna otra base del servidor.
/// </summary>
public sealed partial class DatabaseInitializer(SqlConnectionFactory factory, ILogger<DatabaseInitializer> logger)
{
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await EnsureDatabaseAsync(cancellationToken);

        await using var db = await factory.OpenAsync(cancellationToken);
        foreach (var (name, sql) in LoadScripts())
        {
            foreach (var batch in SplitBatches(sql))
                await db.ExecuteAsync(new CommandDefinition(batch, commandTimeout: 120, cancellationToken: cancellationToken));

            logger.LogDebug("Script aplicado: {Script}", name);
        }

        logger.LogInformation("Base de datos lista: {Database} en {Server}", factory.DatabaseName, factory.DataSource);
    }

    private async Task EnsureDatabaseAsync(CancellationToken cancellationToken)
    {
        await using var master = new SqlConnection(factory.MasterConnectionString);
        await master.OpenAsync(cancellationToken);

        var exists = await master.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT 1 FROM sys.databases WHERE name = @name", new { name = factory.DatabaseName }, cancellationToken: cancellationToken));

        if (exists is not null)
            return;

        // El nombre no se puede parametrizar en CREATE DATABASE; QUOTENAME evita cualquier inyección.
        await master.ExecuteAsync(new CommandDefinition(
            "DECLARE @sql NVARCHAR(400) = N'CREATE DATABASE ' + QUOTENAME(@name); EXEC (@sql);",
            new { name = factory.DatabaseName }, cancellationToken: cancellationToken));

        logger.LogInformation("Base {Database} creada en {Server}", factory.DatabaseName, factory.DataSource);
    }

    private static IEnumerable<(string Name, string Sql)> LoadScripts()
    {
        var assembly = Assembly.GetExecutingAssembly();
        foreach (var name in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)).Order())
        {
            using var stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new StreamReader(stream);
            yield return (name, reader.ReadToEnd());
        }
    }

    /// <summary>Separa el script en lotes por las líneas "GO" (igual que SSMS).</summary>
    private static IEnumerable<string> SplitBatches(string sql) =>
        GoSeparator().Split(sql).Select(b => b.Trim()).Where(b => b.Length > 0);

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoSeparator();
}
