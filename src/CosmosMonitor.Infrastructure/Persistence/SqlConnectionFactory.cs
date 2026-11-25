using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure.Persistence;

/// <summary>
/// Crea conexiones al SQL Server LOCAL.
/// Candado de seguridad: si la cadena apunta a otro equipo (ej. un servidor de la red), el monitor se niega a arrancar,
/// salvo que se habilite explícitamente <see cref="CosmosMonitorOptions.AllowRemoteDatabase"/>.
/// </summary>
public sealed class SqlConnectionFactory
{
    private readonly string _connectionString;

    public string DataSource { get; }
    public string DatabaseName { get; }

    /// <summary>Cadena hacia master del mismo servidor (solo para crear la base si no existe).</summary>
    public string MasterConnectionString { get; }

    public SqlConnectionFactory(IOptions<CosmosMonitorOptions> options)
    {
        var opts = options.Value;
        if (string.IsNullOrWhiteSpace(opts.ConnectionString))
            throw new InvalidOperationException("Falta la cadena de conexión 'CosmosMonitor:ConnectionString'.");

        var builder = new SqlConnectionStringBuilder(opts.ConnectionString);
        if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
            throw new InvalidOperationException("La cadena de conexión debe indicar la base (Database=CosmosMonitorDB).");

        if (!opts.AllowRemoteDatabase && !IsLocal(builder.DataSource))
            throw new InvalidOperationException(
                $"El Monitor de servidores solo puede usar el SQL Server de este equipo, y la cadena apunta a '{builder.DataSource}'. " +
                "Si de verdad hay permiso para usar otro servidor, habilitar CosmosMonitor:AllowRemoteDatabase.");

        if (string.IsNullOrWhiteSpace(builder.ApplicationName) || builder.ApplicationName.StartsWith("Core Microsoft SqlClient", StringComparison.OrdinalIgnoreCase))
            builder.ApplicationName = "CosmosMonitor";

        _connectionString = builder.ConnectionString;
        DataSource = builder.DataSource;
        DatabaseName = builder.InitialCatalog;
        MasterConnectionString = new SqlConnectionStringBuilder(_connectionString) { InitialCatalog = "master" }.ConnectionString;
    }

    public async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <summary>Acepta solo nombres que significan "este equipo".</summary>
    public static bool IsLocal(string dataSource)
    {
        // Quitar prefijo de protocolo (tcp:, np:, lpc:) y puerto (",1433"); la instancia ("\SQLEXPRESS") se ignora.
        var host = dataSource.Trim();
        var colon = host.IndexOf(':');
        if (colon is > 0 and < 4)
            host = host[(colon + 1)..];

        host = host.Split(',')[0].Split('\\')[0].Trim();

        if (host.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase))
            return true;

        return host is "." or "(local)" or "127.0.0.1" or "::1"
            || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}
