using System.Net;
using CosmosMonitor.Api.Cli;
using CosmosMonitor.Api.Endpoints;
using CosmosMonitor.Api.Realtime;
using CosmosMonitor.Api.Workers;
using CosmosMonitor.Application;
using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Infrastructure;
using CosmosMonitor.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

// Los comandos de consola (reset-password, import-monitoreosis…) no se pasan a la configuración.
var isCli = CliCommands.IsCommand(args);
var builder = WebApplication.CreateBuilder(isCli ? [] : args);

var monitorOptions = builder.Configuration.GetSection(CosmosMonitorOptions.SectionName).Get<CosmosMonitorOptions>() ?? new();

// Solo 127.0.0.1: la API no es accesible desde ningún otro equipo de la red.
builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, monitorOptions.Port));

// ---- Capas (Onion) ----
var monitoring = builder.Configuration.GetSection("Monitoring");
var policy = new MonitorPolicy(
    checkInterval: TimeSpan.FromSeconds(monitoring.GetValue("CheckIntervalSeconds", 30)),
    retryInterval: TimeSpan.FromSeconds(monitoring.GetValue("RetryIntervalSeconds", 5)),
    failuresToConfirmDown: monitoring.GetValue("FailuresToConfirmDown", 4),
    successesToConfirmUp: monitoring.GetValue("SuccessesToConfirmUp", 2),
    slowThreshold: TimeSpan.FromMilliseconds(monitoring.GetValue("SlowThresholdMs", 1500)));

builder.Services.AddApplication(policy);
builder.Services.AddInfrastructure(builder.Configuration);

// ---- Login: cookie HttpOnly + SameSite=Strict (no se guarda ningún token en el navegador) ----
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(cookie =>
    {
        cookie.Cookie.Name = "cosmos.auth";
        cookie.Cookie.HttpOnly = true;
        cookie.Cookie.SameSite = SameSiteMode.Strict;
        cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        cookie.ExpireTimeSpan = TimeSpan.FromHours(12);
        cookie.SlidingExpiration = true;
        // Es una API: sin sesión → 401, sin permiso → 403 (nada de redirecciones).
        cookie.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; };
        cookie.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; };
        // Una sesión deja de valer si el usuario se borra o bloquea, cambia de rol o cambia su contraseña.
        cookie.Events.OnValidatePrincipal = AuthEndpoints.ValidateSessionAsync;
    });

builder.Services.AddAuthorizationBuilder()
    // Todo exige sesión salvo lo marcado como anónimo (login, estado, health, archivos del frontend).
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy("Admin", p => p.RequireRole("Admin"));

// ---- Presentación ----
builder.Services.AddSignalR();
builder.Services.AddSingleton<IMonitorEvents, SignalRMonitorEvents>();

// El worker es a la vez el servicio en segundo plano y el planificador que usan los casos de uso.
builder.Services.AddSingleton<MonitoringWorker>();
builder.Services.AddSingleton<IMonitorScheduler>(sp => sp.GetRequiredService<MonitoringWorker>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<MonitoringWorker>());

// Vigilancia de la red de la empresa (DNS, internet, certificados, publicación en internet).
builder.Services.AddHostedService<NetworkHealthWorker>();

builder.Services.AddProblemDetails();
builder.Services.AddCors(cors => cors.AddDefaultPolicy(p => p
    .WithOrigins([.. monitorOptions.DevCorsOrigins])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

var app = builder.Build();

// Crear/actualizar la base local antes de nada.
await app.Services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);

if (isCli)
    return await CliCommands.RunAsync(args, app.Services);

// Una petición mal formada (JSON inválido, etc.) es error del cliente: 400, no 500.
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
    app.UseCors();

// Frontend compilado servido desde wwwroot (sin sesión: la propia app muestra el login).
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapAuthEndpoints();
app.MapMonitorEndpoints();
app.MapHub<MonitorHub>("/hubs/monitor");
app.MapFallbackToFile("index.html").AllowAnonymous();

app.Run();
return 0;
