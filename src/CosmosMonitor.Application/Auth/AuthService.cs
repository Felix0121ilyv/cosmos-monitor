using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Users;
using Microsoft.Extensions.Logging;

namespace CosmosMonitor.Application.Auth;

public sealed record UserDto(int Id, string Username, string Role, DateTimeOffset CreatedAt, DateTimeOffset? LastLoginAt, bool IsLocked);

public sealed record LoginResult(bool Succeeded, UserDto? User, string? Error)
{
    public static LoginResult Fail(string error) => new(false, null, error);
}

public sealed record AuthCommandResult(bool Succeeded, string? Error, UserDto? User = null)
{
    public static AuthCommandResult Fail(string error) => new(false, error);
}

/// <summary>
/// Login local de Cosmos Monitor.
///  - No hay contraseña por defecto: si no existe ningún usuario, se pide crear el administrador.
///  - Tras 5 intentos fallidos la cuenta se bloquea 15 minutos.
///  - El mensaje de error no revela si el usuario existe.
/// </summary>
public sealed class AuthService(IUserRepository users, IPasswordHasher hasher, TimeProvider clock, ILogger<AuthService> logger)
{
    private const string InvalidCredentials = "Usuario o contraseña incorrectos.";

    // Hash de una contraseña cualquiera: se verifica contra él cuando el usuario no existe,
    // para que la respuesta tarde lo mismo y no delate qué usuarios existen.
    private readonly Lazy<string> _dummyHash = new(() => hasher.Hash("cosmos-dummy-password-0"));

    public async Task<bool> IsSetupRequiredAsync(CancellationToken cancellationToken) =>
        !await users.AnyAsync(cancellationToken);

    /// <summary>Crea el primer administrador. Solo funciona mientras no exista ningún usuario.</summary>
    public async Task<AuthCommandResult> SetupAsync(string username, string password, CancellationToken cancellationToken)
    {
        if (await users.AnyAsync(cancellationToken))
            return AuthCommandResult.Fail("La configuración inicial ya se hizo.");

        return await CreateUserAsync(username, password, UserRole.Admin, cancellationToken);
    }

    public async Task<AuthCommandResult> CreateUserAsync(string username, string password, UserRole role, CancellationToken cancellationToken)
    {
        string normalized;
        try
        {
            normalized = User.NormalizeUsername(username);
        }
        catch (ArgumentException)
        {
            return AuthCommandResult.Fail("Escribe un correo (por ejemplo, admin.cosmos@gmail.com) o un usuario de 3 a 50 caracteres: letras, números, punto, guion o guion bajo.");
        }

        if (User.ValidatePassword(password, normalized) is { } problem)
            return AuthCommandResult.Fail(problem);

        if (await users.GetByUsernameAsync(normalized, cancellationToken) is not null)
            return AuthCommandResult.Fail("Ese usuario ya existe.");

        var user = new User(0, normalized, hasher.Hash(password), role, clock.GetUtcNow());
        var id = await users.AddAsync(user, cancellationToken);
        logger.LogInformation("Usuario creado: {User} ({Role})", normalized, role);

        var created = await users.GetByIdAsync(id, cancellationToken);
        return new AuthCommandResult(true, null, created is null ? null : ToDto(created));
    }

    public async Task<LoginResult> LoginAsync(string username, string password, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        User? user = null;

        try
        {
            user = await users.GetByUsernameAsync(User.NormalizeUsername(username), cancellationToken);
        }
        catch (ArgumentException)
        {
            // Formato inválido: se trata igual que un usuario inexistente.
        }

        if (user is null)
        {
            hasher.Verify(password ?? "", _dummyHash.Value);
            return LoginResult.Fail(InvalidCredentials);
        }

        if (user.IsLocked(now))
            return LoginResult.Fail($"Cuenta bloqueada por intentos fallidos. Intenta después de las {user.LockedUntil!.Value.ToLocalTime():HH:mm}.");

        if (!hasher.Verify(password ?? "", user.PasswordHash))
        {
            user.RegisterFailedLogin(now);
            await users.UpdateAsync(user, cancellationToken);
            logger.LogWarning("Intento de login fallido para {User}", user.Username);

            return user.IsLocked(now)
                ? LoginResult.Fail($"Demasiados intentos fallidos. Cuenta bloqueada hasta las {user.LockedUntil!.Value.ToLocalTime():HH:mm}.")
                : LoginResult.Fail(InvalidCredentials);
        }

        user.RegisterSuccessfulLogin(now);
        await users.UpdateAsync(user, cancellationToken);
        return new LoginResult(true, ToDto(user), null);
    }

    public async Task<AuthCommandResult> ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null)
            return AuthCommandResult.Fail("Usuario no encontrado.");

        if (!hasher.Verify(currentPassword ?? "", user.PasswordHash))
            return AuthCommandResult.Fail("La contraseña actual no es correcta.");

        return await SetPasswordAsync(user, newPassword, cancellationToken);
    }

    /// <summary>Restablece la contraseña sin pedir la actual (solo desde la consola del equipo).</summary>
    public async Task<AuthCommandResult> ResetPasswordAsync(string username, string newPassword, CancellationToken cancellationToken)
    {
        User? user;
        try
        {
            user = await users.GetByUsernameAsync(User.NormalizeUsername(username), cancellationToken);
        }
        catch (ArgumentException)
        {
            user = null;
        }

        return user is null ? AuthCommandResult.Fail("Usuario no encontrado.") : await SetPasswordAsync(user, newPassword, cancellationToken);
    }

    public async Task<IReadOnlyList<UserDto>> ListUsersAsync(CancellationToken cancellationToken) =>
        (await users.ListAsync(cancellationToken)).Select(ToDto).ToList();

    public async Task<AuthCommandResult> DeleteUserAsync(int id, int currentUserId, CancellationToken cancellationToken)
    {
        if (id == currentUserId)
            return AuthCommandResult.Fail("No puedes borrar tu propio usuario.");

        var all = await users.ListAsync(cancellationToken);
        var target = all.FirstOrDefault(u => u.Id == id);
        if (target is null)
            return AuthCommandResult.Fail("Usuario no encontrado.");

        if (target.Role == UserRole.Admin && all.Count(u => u.Role == UserRole.Admin) == 1)
            return AuthCommandResult.Fail("No se puede borrar el último administrador.");

        await users.DeleteAsync(id, cancellationToken);
        return new AuthCommandResult(true, null);
    }

    public async Task<UserDto?> GetUserAsync(int id, CancellationToken cancellationToken) =>
        await users.GetByIdAsync(id, cancellationToken) is { } u ? ToDto(u) : null;

    /// <summary>
    /// Datos para validar una sesión abierta: rol actual y "sello" de la contraseña.
    /// Null si el usuario ya no existe o está bloqueado (la sesión debe cerrarse).
    /// </summary>
    public async Task<(string Role, string Stamp)?> GetSessionAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(userId, cancellationToken);
        if (user is null || user.IsLocked(clock.GetUtcNow()))
            return null;
        return (user.Role.ToString(), SessionStamp(user.PasswordHash));
    }

    /// <summary>Cambia cuando cambia la contraseña: invalida las sesiones abiertas con la clave anterior.</summary>
    public static string SessionStamp(string passwordHash) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(passwordHash)))[..16];

    private async Task<AuthCommandResult> SetPasswordAsync(User user, string newPassword, CancellationToken cancellationToken)
    {
        if (User.ValidatePassword(newPassword, user.Username) is { } problem)
            return AuthCommandResult.Fail(problem);

        user.ChangePasswordHash(hasher.Hash(newPassword));
        await users.UpdateAsync(user, cancellationToken);
        logger.LogInformation("Contraseña cambiada para {User}", user.Username);
        return new AuthCommandResult(true, null, ToDto(user));
    }

    private UserDto ToDto(User u) =>
        new(u.Id, u.Username, u.Role.ToString(), u.CreatedAt, u.LastLoginAt, u.IsLocked(clock.GetUtcNow()));
}
