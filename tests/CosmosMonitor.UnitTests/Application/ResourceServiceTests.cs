using CosmosMonitor.Application.Resources;
using CosmosMonitor.Domain.Probes;

namespace CosmosMonitor.UnitTests.Application;

/// <summary>Traducción del formulario a dominio y mensajes de validación.</summary>
public class ResourceServiceTests
{
    private static ResourceInput Server(params ProbeInput[] probes) =>
        new("SRV-WEB-01", "10.0.0.10", "Server", "Web", true, probes);

    [Fact]
    public void Construye_un_servidor_valido_con_sus_pruebas()
    {
        var ok = ResourceService.TryBuild(0, Server(new("Icmp"), new("tcp", Port: 3389), new("Http", Url: "https://sitio.local/health")), out var resource, out var errors);

        Assert.True(ok);
        Assert.Empty(errors);
        Assert.Equal(3, resource!.Probes.Count);
        Assert.Equal(ProbeKind.Tcp, resource.Probes[1].Kind);
        Assert.True(resource.Probes[2].IsCritical); // HTTP es crítica por defecto
        Assert.False(resource.Probes[0].IsCritical); // Ping no
    }

    [Fact]
    public void Reune_todos_los_errores_para_el_formulario()
    {
        var input = new ResourceInput("SRV", "10.0.0.10", "Nave", null, true, [new("Tcp", Port: 0), new("Http", Url: "no-es-url")]);

        var ok = ResourceService.TryBuild(0, input, out _, out var errors);

        Assert.False(ok);
        Assert.Equal(3, errors.Length);
        Assert.Contains(errors, e => e.Contains("Tipo de recurso"));
        Assert.Contains(errors, e => e.StartsWith("Prueba 1:"));
        Assert.Contains(errors, e => e.StartsWith("Prueba 2:"));
        Assert.DoesNotContain(errors, e => e.Contains("Parameter"));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    [InlineData(1e12)]
    public void Timeout_absurdo_da_mensaje_y_no_excepcion(double timeout)
    {
        var ok = ResourceService.TryBuild(0, Server(new ProbeInput("Icmp", TimeoutSeconds: timeout)), out _, out var errors);

        Assert.False(ok);
        Assert.Single(errors);
    }

    [Fact]
    public void Tipo_de_prueba_desconocido_se_rechaza()
    {
        var ok = ResourceService.TryBuild(0, Server(new ProbeInput("Snmp")), out _, out var errors);

        Assert.False(ok);
        Assert.Contains("tipo de prueba no válido", errors[0]);
    }

    [Fact]
    public void Nombre_vacio_se_rechaza()
    {
        var ok = ResourceService.TryBuild(0, new ResourceInput(" ", "10.0.0.1", "Server", null, true, [new("Icmp")]), out _, out var errors);

        Assert.False(ok);
        Assert.Contains("nombre", errors[0], StringComparison.OrdinalIgnoreCase);
    }
}
