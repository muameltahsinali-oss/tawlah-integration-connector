using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TIC.Application.Orders;
using TIC.Core.Abstractions;
using TIC.Infrastructure.Ipc;
using TIC.Infrastructure.Realtime;
using TIC.Shared;

namespace TIC.Infrastructure.Workers;

public sealed class OrderSyncWorker : BackgroundService
{
    private readonly ILogger<OrderSyncWorker> _logger;
    private readonly IConnectorConfigurationStore _config;
    private readonly IQueueStore _queue;
    private readonly OrderSyncService _sync;
    private readonly IEnumerable<IRealtimeTransport> _transports;
    private readonly PusherRealtimeTransport _pusher;
    private IRealtimeTransport? _activeTransport;

    public OrderSyncWorker(
        ILogger<OrderSyncWorker> logger,
        IConnectorConfigurationStore config,
        IQueueStore queue,
        OrderSyncService sync,
        IEnumerable<IRealtimeTransport> transports,
        PusherRealtimeTransport pusher)
    {
        _logger = logger;
        _config = config;
        _queue = queue;
        _sync = sync;
        _transports = transports;
        _pusher = pusher;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await _queue.InitializeAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            if (!_config.IsConfigured)
            {
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }

            await EnsureTransportAsync(stoppingToken);
            await ProcessQueueAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private async Task EnsureTransportAsync(CancellationToken stoppingToken)
    {
        if (_activeTransport is not null)
        {
            return;
        }

        var settings = _config.Load();
        try
        {
            if (!string.IsNullOrWhiteSpace(settings.PusherKey) && !string.IsNullOrWhiteSpace(settings.PusherCluster))
            {
                _activeTransport = _pusher;
                await _pusher.StartAsync(order => _sync.IngestOrderAsync(order, stoppingToken), stoppingToken);
                _logger.LogInformation("Realtime transport: Pusher");
                return;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Pusher unavailable, falling back to polling.");
        }

        _activeTransport = _transports.First(t => t.TransportName == "Polling");
        await _activeTransport.StartAsync(order => _sync.IngestOrderAsync(order, stoppingToken), stoppingToken);
        _logger.LogInformation("Realtime transport: Polling");
    }

    private async Task ProcessQueueAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var item = await _queue.DequeueNextAsync(stoppingToken);
            if (item is null)
            {
                break;
            }

            try
            {
                await _sync.ProcessQueuedItemAsync(item, stoppingToken);
                await _queue.MarkSucceededAsync(item.Id, stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed processing queue item {QueueId}", item.Id);
                var deadLetter = item.AttemptCount >= 5;
                await _queue.MarkFailedAsync(item.Id, ex.Message, deadLetter, stoppingToken);
            }
        }
    }
}

public sealed class HealthMonitorWorker : BackgroundService
{
    private readonly IHealthMonitor _monitor;
    private readonly ITawlahApiClient _api;

    public HealthMonitorWorker(IHealthMonitor monitor, ITawlahApiClient api)
    {
        _monitor = monitor;
        _api = api;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _monitor.RunCheckAsync(stoppingToken);
                var snapshot = _monitor.GetSnapshot();
                await _api.SendHeartbeatAsync(snapshot, stoppingToken);
            }
            catch
            {
                // Continue monitoring loop.
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}

public sealed class IpcWorker : BackgroundService
{
    private readonly IHealthMonitor _health;
    private readonly IConnectorConfigurationStore _config;
    private readonly ICompatibilityReporter _compatibility;
    private readonly ISchemaDiscoveryService _discovery;
    private readonly IDriverRegistry _drivers;
    private NamedPipeIpcServer? _server;

    public IpcWorker(
        IHealthMonitor health,
        IConnectorConfigurationStore config,
        ICompatibilityReporter compatibility,
        ISchemaDiscoveryService discovery,
        IDriverRegistry drivers)
    {
        _health = health;
        _config = config;
        _compatibility = compatibility;
        _discovery = discovery;
        _drivers = drivers;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _server = new NamedPipeIpcServer(HandleAsync);
        _server.Start();
        return Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task<IpcResponse> HandleAsync(IpcRequest request)
    {
        try
        {
            return request.Command switch
            {
                IpcCommand.GetStatus => new IpcResponse { Success = true, Status = await BuildStatusAsync() },
                IpcCommand.RunCompatibilityReport => await BuildCompatibilityAsync(),
                IpcCommand.GetRecentLogs => new IpcResponse { Success = true, LogLines = ReadLogs(request.LogLineCount) },
                IpcCommand.ExportDiagnostics => new IpcResponse
                {
                    Success = true,
                    DiagnosticsBundlePath = _health.ExportDiagnosticsBundle()
                },
                IpcCommand.TestConnections => new IpcResponse { Success = true, Status = await BuildStatusAsync() },
                _ => new IpcResponse { Success = true, Status = await BuildStatusAsync() }
            };
        }
        catch (Exception ex)
        {
            return new IpcResponse { Success = false, Error = ex.Message };
        }
    }

    private async Task<SystemStatusDto> BuildStatusAsync()
    {
        await _health.RunCheckAsync();
        var snapshot = _health.GetSnapshot();
        var settings = _config.Load();
        return new SystemStatusDto
        {
            ServiceStatus = snapshot.ServiceStatus.ToString(),
            ApiStatus = snapshot.ApiStatus.ToString(),
            SqlStatus = snapshot.SqlStatus.ToString(),
            DriverStatus = snapshot.DriverStatus.ToString(),
            SyncStatus = snapshot.SyncStatus.ToString(),
            QueueDepth = snapshot.QueueDepth,
            CurrentRestaurant = snapshot.CurrentRestaurant,
            Version = snapshot.Version,
            IsConfigured = _config.IsConfigured,
            SimulationMode = settings.SimulationMode
        };
    }

    private async Task<IpcResponse> BuildCompatibilityAsync()
    {
        var settings = _config.Load();
        var metadata = await _discovery.DiscoverAsync(settings.SqlConnectionString, settings.DatabaseName);
        var driver = _drivers.GetDriver(settings.DriverId);
        DriverHealth? health = null;
        if (driver is not null)
        {
            health = await driver.GetHealthAsync(new DriverContext
            {
                ConnectionString = settings.SqlConnectionString,
                DatabaseName = settings.DatabaseName,
                Metadata = metadata
            });
        }

        var report = _compatibility.BuildReport(metadata, health);
        return new IpcResponse
        {
            Success = true,
            CompatibilityReportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })
        };
    }

    private static IReadOnlyList<string> ReadLogs(int count)
    {
        var logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Tawlah", "TIC", "logs");
        if (!Directory.Exists(logDir))
        {
            return Array.Empty<string>();
        }

        var latest = Directory.GetFiles(logDir, "tic-*.log").OrderByDescending(f => f).FirstOrDefault();
        if (latest is null)
        {
            return Array.Empty<string>();
        }

        var lines = File.ReadAllLines(latest);
        return lines.TakeLast(Math.Max(1, count)).ToList();
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        await base.StopAsync(cancellationToken);
    }
}
