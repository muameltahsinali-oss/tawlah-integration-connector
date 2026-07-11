namespace TIC.Core.Abstractions;

public interface ISchemaDiscoveryService
{
    Task<DatabaseMetadata> DiscoverAsync(string connectionString, string? databaseName = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListSqlInstancesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListDatabasesAsync(string connectionString, CancellationToken cancellationToken = default);
}

public interface ICompatibilityReporter
{
    CompatibilityReport BuildReport(DatabaseMetadata metadata, DriverHealth? driverHealth = null);
}

public interface IMappingEngine
{
    MappingProfile LoadProfile();
    void SaveProfile(MappingProfile profile);
    MappingProfile AutoMap(TawlahOrder order, DatabaseMetadata metadata, IReadOnlyList<CatalogItem> catalog);
    Dictionary<string, object?> MapOrderToParameters(TawlahOrder order, MappingProfile profile, DatabaseMetadata metadata);
}

public sealed class CatalogItem
{
    public long Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }
}

public interface IQueueStore
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<long> EnqueueAsync(TawlahOrder order, CancellationToken cancellationToken = default);
    Task<QueuedOrder?> DequeueNextAsync(CancellationToken cancellationToken = default);
    Task MarkSucceededAsync(long queueId, CancellationToken cancellationToken = default);
    Task MarkFailedAsync(long queueId, string error, bool deadLetter, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(long orderId, string idempotencyKey, CancellationToken cancellationToken = default);
    Task<int> GetPendingCountAsync(CancellationToken cancellationToken = default);
}

public interface ITawlahApiClient
{
    Task<ConnectorAuthInfo> VerifyAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TawlahOrder>> GetOrdersAsync(DateTimeOffset? since = null, CancellationToken cancellationToken = default);
    Task<TawlahOrder?> GetOrderAsync(long orderId, CancellationToken cancellationToken = default);
    Task AcknowledgeAsync(long orderId, string eventName, string? posReference = null, string? errorCode = null, string? errorMessage = null, CancellationToken cancellationToken = default);
    Task SendHeartbeatAsync(object healthSnapshot, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CatalogItem>> GetCatalogAsync(CancellationToken cancellationToken = default);
}

public sealed class ConnectorAuthInfo
{
    public long InstallationId { get; init; }
    public long MenuId { get; init; }
    public string? MenuName { get; init; }
    public string Driver { get; init; } = "speedo";
}

public interface IRealtimeTransport
{
    string TransportName { get; }
    bool IsConnected { get; }
    Task StartAsync(Func<TawlahOrder, Task> onOrder, CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
}

public interface IHealthMonitor
{
    SystemHealthSnapshot GetSnapshot();
    Task RunCheckAsync(CancellationToken cancellationToken = default);
    string ExportDiagnosticsBundle();
}

public sealed class SystemHealthSnapshot
{
    public HealthStatus ServiceStatus { get; init; } = HealthStatus.Healthy;
    public HealthStatus ApiStatus { get; init; } = HealthStatus.Unknown;
    public HealthStatus SqlStatus { get; init; } = HealthStatus.Unknown;
    public HealthStatus DriverStatus { get; init; } = HealthStatus.Unknown;
    public HealthStatus SyncStatus { get; init; } = HealthStatus.Unknown;
    public int QueueDepth { get; init; }
    public string? CurrentRestaurant { get; init; }
    public string Version { get; init; } = "1.0.0";
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
}

public interface IConnectorConfigurationStore
{
    ConnectorSettings Load();
    void Save(ConnectorSettings settings);
    bool IsConfigured { get; }
    string DataDirectory { get; }
}

public sealed class ConnectorSettings
{
    public long MenuId { get; set; }
    public string ApiBaseUrl { get; set; } = "https://api.tawlah.rest/api/connector/v1";
    public string ConnectorToken { get; set; } = string.Empty;
    public string DriverId { get; set; } = "speedo";
    public string SqlConnectionString { get; set; } = string.Empty;
    public string? DatabaseName { get; set; }
    public bool SimulationMode { get; set; }
    public bool DryRun { get; set; }
    public IReadOnlyList<string> IngestStatuses { get; set; } = new[] { "submitted", "paid" };
    public string? PusherKey { get; set; }
    public string? PusherCluster { get; set; }
}

public interface IDriverRegistry
{
    IDriver? GetDriver(string driverId);
    IReadOnlyList<IDriver> GetAll();
}

public interface IUpdateChecker
{
    Task<string?> CheckLatestVersionAsync(CancellationToken cancellationToken = default);
}
