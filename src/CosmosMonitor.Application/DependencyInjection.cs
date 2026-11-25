using CosmosMonitor.Application.Alerts;
using CosmosMonitor.Application.Auth;
using CosmosMonitor.Application.Import;
using CosmosMonitor.Application.Monitoring;
using CosmosMonitor.Application.Queries;
using CosmosMonitor.Application.Resources;
using CosmosMonitor.Domain.Monitoring;
using Microsoft.Extensions.DependencyInjection;

namespace CosmosMonitor.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services, MonitorPolicy policy)
    {
        services.AddSingleton(policy);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<MonitoringQueries>();
        services.AddScoped<AlertService>();
        services.AddScoped<ResourceChecker>();
        services.AddSingleton<CheckScheduleService>();
        services.AddSingleton<RecentChecksBoard>();
        services.AddScoped<ResourceService>();
        services.AddScoped<AuthService>();
        services.AddScoped<MonitoreoSisImportService>();
        return services;
    }
}
