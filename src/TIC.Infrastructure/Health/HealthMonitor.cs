using System.Text.Json;
using TIC.Core.Abstractions;
using TIC.Shared;

namespace TIC.Infrastructure.Health;

public sealed class HealthMonitor : IHealthMonitor
{
    private readonly IConnectorConfigurationStore _config;
    private readonly ITawlahApiClient _api;
    private readonly IQueueStore _queue;
    private readonly IDriverRegistry _drivers;
    private readonly ISchemaDiscoveryService _discovery;
    private SystemHealthSnapshot _snapshot = new();

    public HealthMonitor(
        IConnectorConfigurationStore config,
        ITawlahApiClient api,
        IQueueStore queue,
        IDriverRegistry drivers,
        ISchemaDiscoveryService discovery)
    {
        _config = config;
        _api = api;
        _queue = queue;
        _drivers = drivers;
        _discovery = discovery;
    }

    public SystemHealthSnapshot GetSnapshot() => _snapshot;

    public async Task RunCheckAsync(CancellationToken cancellationToken = default)
    {
        var settings = _config.Load();
        var apiStatus = HealthStatus.Unknown;
        var sqlStatus = HealthStatus.Unknown;
        var driverStatus = HealthStatus.Unknown;
        string? restaurant = null;

        if (_config.IsConfigured)
        {
            try
            {
                var auth = await _api.VerifyAsync(cancellationToken);
                apiStatus = HealthStatus.Healthy;
                restaurant = auth.MenuName ?? $"Menu {auth.MenuId}";
            }
            catch
            {
                apiStatus = HealthStatus.Unhealthy;
            }

            try
            {
                await _discovery.ListDatabasesAsync(settings.SqlConnectionString, cancellationToken);
                sqlStatus = HealthStatus.Healthy;
            }
            catch
            {
                sqlStatus = HealthStatus.Unhealthy;
            }

            var driver = _drivers.GetDriver(settings.DriverId);
            if (driver is not null)
            {
                try
                {
                    var health = await driver.GetHealthAsync(new DriverContext
                    {
                        ConnectionString = settings.SqlConnectionString,
                        DatabaseName = settings.DatabaseName
                    }, cancellationToken);
                    driverStatus = health.Status;
                }
                catch
                {
                    driverStatus = HealthStatus.Unhealthy;
                }
            }
        }

        var queueDepth = await _queue.GetPendingCountAsync(cancellationToken);
        _snapshot = new SystemHealthSnapshot
        {
            ServiceStatus = HealthStatus.Healthy,
            ApiStatus = apiStatus,
            SqlStatus = sqlStatus,
            DriverStatus = driverStatus,
            SyncStatus = queueDepth > 50 ? HealthStatus.Degraded : HealthStatus.Healthy,
            QueueDepth = queueDepth,
            CurrentRestaurant = restaurant,
            Version = TicConstants.Version,
            Timestamp = DateTimeOffset.UtcNow
        };
    }

    public string ExportDiagnosticsBundle()
    {
        var dir = Path.Combine(_config.DataDirectory, "diagnostics", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "health.json"), JsonSerializer.Serialize(_snapshot, new JsonSerializerOptions { WriteIndented = true }));
        var logDir = Path.Combine(_config.DataDirectory, "logs");
        if (Directory.Exists(logDir))
        {
            var latestLog = Directory.GetFiles(logDir, "tic-*.log").OrderByDescending(f => f).FirstOrDefault();
            if (latestLog is not null)
            {
                File.Copy(latestLog, Path.Combine(dir, Path.GetFileName(latestLog)), true);
            }
        }

        return dir;
    }
}
