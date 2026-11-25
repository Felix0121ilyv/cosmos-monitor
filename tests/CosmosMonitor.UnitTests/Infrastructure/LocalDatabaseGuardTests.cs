using CosmosMonitor.Infrastructure;
using CosmosMonitor.Infrastructure.Persistence;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.UnitTests.Infrastructure;

/// <summary>
/// El candado que impide que Cosmos Monitor use un SQL Server que no sea el de este equipo (ej. SRV-DB-01).
/// </summary>
public class LocalDatabaseGuardTests
{
    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST")]
    [InlineData(".")]
    [InlineData(".\\SQLEXPRESS")]
    [InlineData("(local)")]
    [InlineData("127.0.0.1")]
    [InlineData("tcp:localhost,1433")]
    [InlineData("(localdb)\\MSSQLLocalDB")]
    public void Acepta_servidores_de_este_equipo(string dataSource)
    {
        Assert.True(SqlConnectionFactory.IsLocal(dataSource));
    }

    [Fact]
    public void Acepta_el_nombre_de_esta_maquina()
    {
        Assert.True(SqlConnectionFactory.IsLocal(Environment.MachineName + "\\INSTANCIA"));
    }

    [Theory]
    [InlineData("SRV-DB-01")]
    [InlineData("srv-db-01\\MSSQLSERVER")]
    [InlineData("tcp:SRV-DB-01,1433")]
    [InlineData("10.0.0.42")]
    [InlineData("servidor.empresa.com")]
    [InlineData("localhost.otro-dominio.com")]
    public void Rechaza_servidores_remotos(string dataSource)
    {
        Assert.False(SqlConnectionFactory.IsLocal(dataSource));
    }

    [Fact]
    public void No_arranca_si_la_cadena_apunta_a_otro_servidor()
    {
        var options = Options.Create(new CosmosMonitorOptions
        {
            ConnectionString = "Server=SRV-DB-01;Database=CosmosMonitorDB;Integrated Security=True",
        });

        var ex = Assert.Throws<InvalidOperationException>(() => new SqlConnectionFactory(options));
        Assert.Contains("SRV-DB-01", ex.Message);
    }

    [Fact]
    public void Exige_indicar_la_base()
    {
        var options = Options.Create(new CosmosMonitorOptions { ConnectionString = "Server=localhost;Integrated Security=True" });

        Assert.Throws<InvalidOperationException>(() => new SqlConnectionFactory(options));
    }
}
