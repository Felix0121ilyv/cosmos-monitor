using CosmosMonitor.Application.Abstractions;
using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Users;
using Dapper;

namespace CosmosMonitor.Infrastructure.Persistence;

public sealed class AlertRepository(SqlConnectionFactory factory) : IAlertRepository
{
    private const string Select = "SELECT a.*, N'' AS resource_name FROM dbo.alerts a";

    public async Task<Alert?> GetAsync(long id, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<AlertRow>(new CommandDefinition(
            $"{Select} WHERE a.id = @id;", new { id }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task<Alert?> GetByIncidentAsync(long incidentId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<AlertRow>(new CommandDefinition(
            $"{Select} WHERE a.incident_id = @incidentId;", new { incidentId }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task<IReadOnlyList<Alert>> GetUnresolvedAsync(int resourceId, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<AlertRow>(new CommandDefinition(
            $"{Select} WHERE a.resource_id = @resourceId AND a.resolved_at IS NULL;", new { resourceId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<long> AddAsync(Alert alert, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteScalarAsync<long>(new CommandDefinition("""
            INSERT INTO dbo.alerts (resource_id, incident_id, priority, title, message, created_at)
            OUTPUT INSERTED.id
            VALUES (@ResourceId, @IncidentId, @priority, @title, @message, @createdAt);
            """, new
        {
            alert.ResourceId,
            alert.IncidentId,
            priority = alert.Priority.ToString(),
            title = HealthStateRepository.Truncate(alert.Title, 300),
            message = HealthStateRepository.Truncate(alert.Message, 4000),
            createdAt = alert.CreatedAt.Utc(),
        }, cancellationToken: cancellationToken));
    }

    public async Task UpdateAsync(Alert alert, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.alerts
               SET acknowledged_at = @acknowledgedAt, acknowledged_by = @AcknowledgedBy, resolved_at = @resolvedAt
             WHERE id = @Id;
            """, new
        {
            alert.Id,
            acknowledgedAt = alert.AcknowledgedAt?.Utc(),
            alert.AcknowledgedBy,
            resolvedAt = alert.ResolvedAt?.Utc(),
        }, cancellationToken: cancellationToken));
    }
}

public sealed class UserRepository(SqlConnectionFactory factory) : IUserRepository
{
    public async Task<bool> AnyAsync(CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.users) THEN 1 ELSE 0 END;", cancellationToken: cancellationToken)) == 1;
    }

    public async Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<UserRow>(new CommandDefinition(
            "SELECT * FROM dbo.users WHERE id = @id;", new { id }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var row = await db.QuerySingleOrDefaultAsync<UserRow>(new CommandDefinition(
            "SELECT * FROM dbo.users WHERE username = @username;", new { username }, cancellationToken: cancellationToken));
        return row?.ToDomain();
    }

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        var rows = await db.QueryAsync<UserRow>(new CommandDefinition(
            "SELECT * FROM dbo.users ORDER BY username;", cancellationToken: cancellationToken));
        return rows.Select(r => r.ToDomain()).ToList();
    }

    public async Task<int> AddAsync(User user, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO dbo.users (username, password_hash, role, failed_attempts, locked_until, created_at, last_login_at)
            OUTPUT INSERTED.id
            VALUES (@Username, @PasswordHash, @role, @FailedAttempts, @lockedUntil, @createdAt, @lastLoginAt);
            """, Params(user), cancellationToken: cancellationToken));
    }

    public async Task UpdateAsync(User user, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.users
               SET password_hash = @PasswordHash, failed_attempts = @FailedAttempts,
                   locked_until = @lockedUntil, last_login_at = @lastLoginAt
             WHERE id = @Id;
            """, Params(user), cancellationToken: cancellationToken));
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var db = await factory.OpenAsync(cancellationToken);
        return await db.ExecuteAsync(new CommandDefinition(
            "DELETE FROM dbo.users WHERE id = @id;", new { id }, cancellationToken: cancellationToken)) > 0;
    }

    private static object Params(User u) => new
    {
        u.Id,
        u.Username,
        u.PasswordHash,
        role = u.Role.ToString(),
        u.FailedAttempts,
        lockedUntil = u.LockedUntil?.Utc(),
        createdAt = u.CreatedAt.Utc(),
        lastLoginAt = u.LastLoginAt?.Utc(),
    };
}
