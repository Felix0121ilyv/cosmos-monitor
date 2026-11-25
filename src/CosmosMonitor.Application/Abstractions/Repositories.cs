using CosmosMonitor.Domain.Alerts;
using CosmosMonitor.Domain.Diagnostics;
using CosmosMonitor.Domain.Monitoring;
using CosmosMonitor.Domain.Resources;
using CosmosMonitor.Domain.Users;

namespace CosmosMonitor.Application.Abstractions;

/// <summary>Inventario de recursos vigilados.</summary>
public interface IResourceRepository
{
    Task<IReadOnlyList<Resource>> GetAllAsync(CancellationToken cancellationToken);
    Task<Resource?> GetByIdAsync(int id, CancellationToken cancellationToken);

    /// <summary>Guarda un recurso nuevo y devuelve su Id.</summary>
    Task<int> AddAsync(Resource resource, CancellationToken cancellationToken);

    Task<bool> UpdateAsync(Resource resource, CancellationToken cancellationToken);

    /// <summary>Borra el recurso junto con su estado, historial, incidentes y alertas. Sus hijos quedan sin servidor.</summary>
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <summary>Estado vivo de cada recurso (para retomar tras reiniciar el monitor).</summary>
public interface IHealthStateRepository
{
    Task<HealthState?> GetAsync(int resourceId, CancellationToken cancellationToken);

    /// <param name="lastProbes">Resultado de cada prueba en esta verificación (null = conservar los anteriores).</param>
    Task SaveAsync(int resourceId, HealthState state, IReadOnlyList<ProbeOutcome>? lastProbes, CancellationToken cancellationToken);
}

/// <summary>Historial de verificaciones (alimenta los gráficos).</summary>
public interface ICheckHistoryRepository
{
    Task AddAsync(int resourceId, DateTimeOffset checkedAt, CheckEvaluation evaluation, CancellationToken cancellationToken);

    /// <summary>Borra el detalle y los resúmenes más viejos que los límites indicados.</summary>
    Task PurgeAsync(DateTimeOffset rawOlderThan, DateTimeOffset hourlyOlderThan, CancellationToken cancellationToken);
}

public interface IIncidentRepository
{
    Task<Incident?> GetOpenAsync(int resourceId, CancellationToken cancellationToken);
    Task<long> AddAsync(Incident incident, CancellationToken cancellationToken);
    /// <summary>Cierra la caída y guarda qué respondió al volver.</summary>
    Task CloseAsync(long incidentId, DateTimeOffset endedAt, string? recoverySummary, CancellationToken cancellationToken);
}

public interface IAlertRepository
{
    Task<Alert?> GetAsync(long id, CancellationToken cancellationToken);
    Task<Alert?> GetByIncidentAsync(long incidentId, CancellationToken cancellationToken);

    /// <summary>Alertas sin resolver de un recurso.</summary>
    Task<IReadOnlyList<Alert>> GetUnresolvedAsync(int resourceId, CancellationToken cancellationToken);

    Task<long> AddAsync(Alert alert, CancellationToken cancellationToken);

    /// <summary>Guarda "Enterado" y "Resuelta".</summary>
    Task UpdateAsync(Alert alert, CancellationToken cancellationToken);
}

public interface IUserRepository
{
    Task<bool> AnyAsync(CancellationToken cancellationToken);
    Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken);
    Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken);
    Task<int> AddAsync(User user, CancellationToken cancellationToken);
    Task UpdateAsync(User user, CancellationToken cancellationToken);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <summary>Hash de contraseñas (la implementación usa PBKDF2).</summary>
public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}
