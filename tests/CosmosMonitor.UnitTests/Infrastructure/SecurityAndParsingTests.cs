using CosmosMonitor.Infrastructure.External;
using CosmosMonitor.Infrastructure.Security;

namespace CosmosMonitor.UnitTests.Infrastructure;

public class SecurityAndParsingTests
{
    [Fact]
    public void Hash_verifica_la_contrasena_correcta_y_rechaza_otras()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var hash = hasher.Hash("Cosmos-Monitor-2026");

        Assert.StartsWith("pbkdf2-sha512$", hash);
        Assert.DoesNotContain("Cosmos-Monitor-2026", hash);
        Assert.True(hasher.Verify("Cosmos-Monitor-2026", hash));
        Assert.False(hasher.Verify("cosmos-monitor-2026", hash));
        Assert.False(hasher.Verify("Cosmos-Monitor-2026", "basura"));
    }

    [Fact]
    public void Dos_hashes_de_la_misma_contrasena_son_distintos()
    {
        var hasher = new Pbkdf2PasswordHasher();
        Assert.NotEqual(hasher.Hash("Cosmos-Monitor-2026"), hasher.Hash("Cosmos-Monitor-2026"));
    }

    [Theory]
    [InlineData("Server=SRV-DB-01;Database=produccion;User Id=sa;Password=Secreta1;", "SRV-DB-01", null, null)]
    [InlineData("Data Source=10.0.0.75,1500;Initial Catalog=x;User ID=u;Password=p", "10.0.0.75", 1500, null)]
    [InlineData("Server=tcp:srv-web-02\\SQLEXPRESS;Database=x;Integrated Security=True", "srv-web-02", null, "SQLEXPRESS")]
    public void De_la_cadena_SQL_solo_se_extrae_servidor_puerto_e_instancia(string cs, string host, int? port, string? instance)
    {
        Assert.True(MonitoreoSisClient.TryParseSqlTarget(cs, out var h, out var p, out var i));
        Assert.Equal(host, h);
        Assert.Equal(port, p);
        Assert.Equal(instance, i);
    }

    [Theory]
    [InlineData("")]
    [InlineData("esto no es una cadena")]
    [InlineData("Server=.;Database=x")]
    public void Cadenas_SQL_invalidas_o_locales_se_omiten(string cs)
    {
        Assert.False(MonitoreoSisClient.TryParseSqlTarget(cs, out _, out _, out _));
    }
}
