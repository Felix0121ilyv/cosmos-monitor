using System.Net;
using CosmosMonitor.Infrastructure.Network;

namespace CosmosMonitor.UnitTests.Infrastructure;

public class DnsQueryTests
{
    [Fact]
    public void La_pregunta_lleva_el_id_y_el_nombre_en_etiquetas()
    {
        var packet = DnsQuery.BuildQuery(0x1234, "sitio.ejemplo.net");

        Assert.Equal(0x12, packet[0]);
        Assert.Equal(0x34, packet[1]);
        Assert.Equal(5, packet[12]); // "sitio"
        Assert.Equal((byte)'s', packet[13]);
        Assert.Equal([0, 0, 1, 0, 1], packet[^5..]); // fin del nombre, tipo A, clase IN
    }

    [Fact]
    public void Lee_las_direcciones_de_una_respuesta_con_nombre_comprimido()
    {
        var query = DnsQuery.BuildQuery(7, "a.ejemplo.net");
        var response = query.ToList();
        response[2] = 0x81; response[3] = 0x80; // respuesta, sin error
        response[7] = 1; // 1 respuesta
        response.AddRange([0xC0, 12, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 10, 0, 0, 20]);

        var answer = DnsQuery.Parse([.. response], 7, TimeSpan.FromMilliseconds(3));

        Assert.NotNull(answer);
        Assert.True(answer.ServerHealthy);
        Assert.Equal([IPAddress.Parse("10.0.0.20")], answer.Addresses);
    }

    [Fact]
    public void Nombre_inexistente_cuenta_como_servidor_sano_y_fallo_del_servidor_no()
    {
        var query = DnsQuery.BuildQuery(9, "no.existe.net");
        query[2] = 0x81;

        query[3] = 0x83; // NXDOMAIN
        var notFound = DnsQuery.Parse(query, 9, TimeSpan.Zero)!;
        Assert.True(notFound.ServerHealthy);
        Assert.Empty(notFound.Addresses);

        query[3] = 0x82; // SERVFAIL
        Assert.False(DnsQuery.Parse(query, 9, TimeSpan.Zero)!.ServerHealthy);
    }

    [Fact]
    public void Respuesta_con_otro_id_se_ignora()
    {
        var query = DnsQuery.BuildQuery(1, "a.net");
        Assert.Null(DnsQuery.Parse(query, 2, TimeSpan.Zero));
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.31.255.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.1.1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("203.0.113.7", false)]
    public void Distingue_ip_privada_de_publica(string ip, bool isPrivate) =>
        Assert.Equal(isPrivate, DnsQuery.IsPrivate(IPAddress.Parse(ip)));
}
