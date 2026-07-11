namespace TIC.Core.Abstractions;

public sealed class DriverContext
{
    public required string ConnectionString { get; init; }
    public string? DatabaseName { get; init; }
    public bool DryRun { get; init; }
    public DatabaseMetadata? Metadata { get; init; }
}

public sealed class DriverCapabilities
{
    public bool SupportsStoredProcedures { get; init; } = true;
    public bool SupportsDirectSql { get; init; } = true;
    public bool SupportsAutoDiscovery { get; init; } = true;
    public bool SupportsDryRun { get; init; } = true;
}

public sealed class DriverMetadata
{
    public required string DriverId { get; init; }
    public required string DisplayName { get; init; }
    public DatabaseMetadata? Database { get; init; }
    public DateTimeOffset DiscoveredAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class DriverHealth
{
    public required HealthStatus Status { get; init; }
    public string? Message { get; init; }
    public DateTimeOffset CheckedAt { get; init; } = DateTimeOffset.UtcNow;
}

public sealed class DriverResult<T>
{
    public bool Success { get; init; }
    public T? Value { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }

    public static DriverResult<T> Ok(T value) => new() { Success = true, Value = value };
    public static DriverResult<T> Fail(string code, string message) => new() { Success = false, ErrorCode = code, ErrorMessage = message };
}

public enum HealthStatus
{
    Healthy,
    Degraded,
    Unhealthy,
    Unknown
}
