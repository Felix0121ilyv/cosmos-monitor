namespace CosmosMonitor.Domain.Users;

public enum UserRole
{
    /// <summary>Puede ver, editar el inventario, importar y gestionar alertas.</summary>
    Admin = 1,

    /// <summary>Solo mira.</summary>
    Viewer = 2,
}

/// <summary>
/// Usuario de Cosmos Monitor. La contraseña nunca se guarda: solo su hash.
/// Tras <see cref="MaxFailedAttempts"/> intentos fallidos seguidos, la cuenta se bloquea <see cref="LockoutDuration"/>.
/// </summary>
public sealed class User
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    public const int MinPasswordLength = 10;

    public int Id { get; }
    public string Username { get; }
    public string PasswordHash { get; private set; }
    public UserRole Role { get; }
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? LockedUntil { get; private set; }
    public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset? LastLoginAt { get; private set; }

    public User(int id, string username, string passwordHash, UserRole role, DateTimeOffset createdAt,
        int failedAttempts = 0, DateTimeOffset? lockedUntil = null, DateTimeOffset? lastLoginAt = null)
    {
        Username = NormalizeUsername(username);
        if (string.IsNullOrWhiteSpace(passwordHash))
            throw new ArgumentException("Falta el hash de la contraseña.", nameof(passwordHash));
        if (!Enum.IsDefined(role))
            throw new ArgumentException("Rol no válido.", nameof(role));

        Id = id;
        PasswordHash = passwordHash;
        Role = role;
        CreatedAt = createdAt;
        FailedAttempts = failedAttempts;
        LockedUntil = lockedUntil;
        LastLoginAt = lastLoginAt;
    }

    public bool IsLocked(DateTimeOffset now) => LockedUntil is { } until && until > now;

    public void RegisterFailedLogin(DateTimeOffset now)
    {
        FailedAttempts++;
        if (FailedAttempts >= MaxFailedAttempts)
        {
            LockedUntil = now + LockoutDuration;
            FailedAttempts = 0;
        }
    }

    public void RegisterSuccessfulLogin(DateTimeOffset now)
    {
        FailedAttempts = 0;
        LockedUntil = null;
        LastLoginAt = now;
    }

    public void ChangePasswordHash(string newHash)
    {
        if (string.IsNullOrWhiteSpace(newHash))
            throw new ArgumentException("Falta el hash de la contraseña.", nameof(newHash));
        PasswordHash = newHash;
        FailedAttempts = 0;
        LockedUntil = null;
    }

    /// <summary>Usuario en minúsculas, 3–50 caracteres: letras, números, punto, guion y guion bajo.</summary>
    /// <summary>
    /// Usuario en minúsculas, 3–50 caracteres. Puede ser un nombre simple (admin.cosmos)
    /// o un correo (admin.cosmos@gmail.com). Es solo el formato: Cosmos no envía correos.
    /// </summary>
    public static string NormalizeUsername(string username)
    {
        const string message = "Escribe un correo (por ejemplo, admin.cosmos@gmail.com) o un usuario de 3 a 50 caracteres: letras, números, punto, guion o guion bajo.";
        var value = (username ?? "").Trim().ToLowerInvariant();

        if (value.Length is < 3 or > 50 || !value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or '@' or '+'))
            throw new ArgumentException(message, nameof(username));

        if (value.Contains('@'))
        {
            // Forma de correo: una sola @, algo antes y un dominio con punto (sin empezar ni terminar en punto).
            var parts = value.Split('@');
            var valid = parts.Length == 2
                && parts[0].Length > 0
                && parts[1].Contains('.')
                && !parts[1].StartsWith('.') && !parts[1].EndsWith('.')
                && !parts[1].Contains("..")
                && !parts[1].Contains('+');
            if (!valid)
                throw new ArgumentException(message, nameof(username));
        }
        else if (value.Contains('+'))
        {
            throw new ArgumentException(message, nameof(username));
        }

        return value;
    }

    /// <summary>Devuelve el problema de la contraseña o null si es aceptable.</summary>
    public static string? ValidatePassword(string? password, string username)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
            return $"La contraseña debe tener al menos {MinPasswordLength} caracteres.";
        if (password.Length > 128)
            return "La contraseña admite como máximo 128 caracteres.";
        if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            return "La contraseña debe combinar letras y números.";
        // Con un correo, tampoco puede contener la parte antes de la @ (ej. "admin.cosmos").
        var localPart = username.Split('@')[0];
        if (password.Contains(username, StringComparison.OrdinalIgnoreCase) ||
            (localPart.Length >= 3 && password.Contains(localPart, StringComparison.OrdinalIgnoreCase)))
            return "La contraseña no puede contener el nombre de usuario.";
        return null;
    }
}
