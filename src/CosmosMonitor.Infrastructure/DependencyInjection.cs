using System.Net;
using System.Net.Http.Headers;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Application.Import;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Infrastructure.External;
using CosmosMonitor.Infrastructure.Network;
using CosmosMonitor.Infrastructure.Persistence;
using CosmosMonitor.Infrastructure.Probes;
using CosmosMonitor.Infrastructure.Security;
using CosmosMonitor.Infrastructure.Settings;
using CosmosMonitor.Application.Monitoring;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CosmosMonitor.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<CosmosMonitorOptions>(configuration.GetSection(CosmosMonitorOptions.SectionName));

        // Base de datos (SQL Server local).
        services.AddSingleton<SqlConnectionFactory>();
        services.AddSingleton<DatabaseInitializer>();
        services.AddScoped<IResourceRepository, ResourceRepository>();
        services.AddScoped<IHealthStateRepository, HealthStateRepository>();
        services.AddScoped<ICheckHistoryRepository, CheckHistoryRepository>();
        services.AddScoped<IIncidentRepository, IncidentRepository>();
        services.AddSingleton<ICheckScheduleStore, JsonCheckScheduleStore>();
        services.AddScoped<IAlertRepository, AlertRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IMonitoringReadModel, MonitoringReadModel>();

        // Seguridad.
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<ICloudAccessPolicy, ConfiguredCloudAccessPolicy>();

        // Pruebas de red.
        services.AddSingleton<IcmpProbe>();
        services.AddSingleton<TcpProbe>();
        services.AddSingleton<HttpProbe>();
        services.AddSingleton<IProbeRunner, ProbeRunner>();
        services.AddSingleton<INetworkSelfCheck, NetworkSelfCheck>();
        services.AddSingleton<NetworkHealthService>();

        services.AddHttpClient(HttpProbe.ClientName, client =>
            {
                // Se identifica como navegador: algunos firewalls web (ej. el de algunos sitios institucionales) responden 470 a
                // cualquier User-Agent que no sea de navegador, aunque el sitio esté arriba (falso positivo, 20-nov).
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
                client.Timeout = Timeout.InfiniteTimeSpan; // cada prueba controla su propio timeout
            })
            .ConfigurePrimaryHttpMessageHandler(sp => CreateHandler(sp.GetRequiredService<IOptions<CosmosMonitorOptions>>().Value));

        // Lectura de MonitoreoSIS (importación y comparación).
        services.AddScoped<IMonitoreoSisClient, MonitoreoSisClient>();
        services.AddHttpClient(MonitoreoSisClient.ClientName, client =>
            {
                client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CosmosMonitor", "1.0"));
                client.Timeout = TimeSpan.FromSeconds(30);
            })
            .ConfigurePrimaryHttpMessageHandler(sp => CreateHandler(sp.GetRequiredService<IOptions<CosmosMonitorOptions>>().Value));

        return services;
    }

    private const string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0 Safari/537.36";

    private static SocketsHttpHandler CreateHandler(CosmosMonitorOptions opts)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            UseCookies = false,
            Credentials = null,
            UseProxy = opts.UseSystemProxy,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        };

        if (opts.AcceptInvalidCertificates)
            handler.SslOptions.RemoteCertificateValidationCallback = (_, _, _, _) => true;

        return handler;
    }
}
