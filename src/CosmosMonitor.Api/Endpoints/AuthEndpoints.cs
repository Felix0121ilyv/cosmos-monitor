using System.Security.Claims;
using CosmosMonitor.Application.Auth;
using CosmosMonitor.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CosmosMonitor.Api.Endpoints;

public static class AuthEndpoints
{
    public sealed record CredentialsRequest(string Username, string Password);
    public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
    public sealed record CreateUserRequest(string Username, string Password, string Role);

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").AllowAnonymous();

        // Estado: ¿hace falta crear el primer usuario? ¿hay sesión?
        auth.MapGet("/status", async (HttpContext http, AuthService service, CancellationToken ct) => new
        {
            setupRequired = await service.IsSetupRequiredAsync(ct),
            authenticated = http.User.Identity?.IsAuthenticated == true,
            user = http.User.Identity?.IsAuthenticated == true ? CurrentUser(http.User) : null,
        });

        // Primer arranque: crear el administrador (solo si no hay ningún usuario).
        auth.MapPost("/setup", async (CredentialsRequest request, HttpContext http, AuthService service, CancellationToken ct) =>
        {
            var result = await service.SetupAsync(request.Username, request.Password, ct);
            if (!result.Succeeded)
                return Results.BadRequest(new { errors = new[] { result.Error } });

            await SignInAsync(http, result.User!, service, ct);
            return Results.Ok(result.User);
        });

        auth.MapPost("/login", async (CredentialsRequest request, HttpContext http, AuthService service, CancellationToken ct) =>
        {
            var result = await service.LoginAsync(request.Username, request.Password, ct);
            if (!result.Succeeded)
                return Results.Json(new { errors = new[] { result.Error } }, statusCode: StatusCodes.Status401Unauthorized);

            await SignInAsync(http, result.User!, service, ct);
            return Results.Ok(result.User);
        });

        auth.MapPost("/logout", async (HttpContext http) =>
        {
            await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        });

        // ---- Con sesión ----
        var account = app.MapGroup("/api/account");

        account.MapPost("/change-password", async (ChangePasswordRequest request, HttpContext http, AuthService service, CancellationToken ct) =>
        {
            var result = await service.ChangePasswordAsync(UserId(http.User), request.CurrentPassword, request.NewPassword, ct);
            if (!result.Succeeded)
                return Results.BadRequest(new { errors = new[] { result.Error } });

            // La sesión actual se renueva con el sello nuevo; las demás sesiones quedan cerradas.
            await SignInAsync(http, result.User!, service, ct);
            return Results.NoContent();
        });

        // ---- Usuarios (solo administradores) ----
        var users = app.MapGroup("/api/users").RequireAuthorization("Admin");

        users.MapGet("/", (AuthService service, CancellationToken ct) => service.ListUsersAsync(ct));

        users.MapPost("/", async (CreateUserRequest request, AuthService service, CancellationToken ct) =>
        {
            if (!Enum.TryParse<UserRole>(request.Role, ignoreCase: true, out var role) || !Enum.IsDefined(role))
                return Results.BadRequest(new { errors = new[] { "Rol no válido. Use Admin o Viewer." } });

            var result = await service.CreateUserAsync(request.Username, request.Password, role, ct);
            return result.Succeeded ? Results.Ok(result.User) : Results.BadRequest(new { errors = new[] { result.Error } });
        });

        users.MapDelete("/{id:int}", async (int id, ClaimsPrincipal user, AuthService service, CancellationToken ct) =>
        {
            var result = await service.DeleteUserAsync(id, UserId(user), ct);
            return result.Succeeded ? Results.NoContent() : Results.BadRequest(new { errors = new[] { result.Error } });
        });

        return app;
    }

    public static int UserId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;

    public static string UserName(ClaimsPrincipal user) => user.Identity?.Name ?? "desconocido";

    private static object CurrentUser(ClaimsPrincipal user) => new
    {
        id = UserId(user),
        username = UserName(user),
        role = user.FindFirstValue(ClaimTypes.Role),
    };

    /// <summary>Claim con el sello de la contraseña; si deja de coincidir, la sesión se cierra.</summary>
    public const string StampClaim = "cosmos:stamp";

    private static async Task SignInAsync(HttpContext http, UserDto user, AuthService service, CancellationToken ct)
    {
        var session = await service.GetSessionAsync(user.Id, ct);
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(StampClaim, session?.Stamp ?? ""),
        ], CookieAuthenticationDefaults.AuthenticationScheme);

        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }

    /// <summary>
    /// Se ejecuta en cada petición con sesión: si el usuario fue borrado o bloqueado, cambió de rol
    /// o cambió su contraseña en otra sesión, la cookie deja de valer.
    /// </summary>
    public static async Task ValidateSessionAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var service = context.HttpContext.RequestServices.GetRequiredService<AuthService>();
        var session = principal is null ? null : await service.GetSessionAsync(UserId(principal), context.HttpContext.RequestAborted);

        if (session is null
            || session.Value.Role != principal!.FindFirstValue(ClaimTypes.Role)
            || session.Value.Stamp != principal.FindFirstValue(StampClaim))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}
