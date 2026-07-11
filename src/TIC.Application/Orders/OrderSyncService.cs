using System.Text.Json;
using TIC.Core.Abstractions;

namespace TIC.Application.Orders;

public sealed class OrderSyncService
{
    private readonly ITawlahApiClient _api;
    private readonly IQueueStore _queue;
    private readonly IMappingEngine _mapping;
    private readonly IDriverRegistry _drivers;
    private readonly IConnectorConfigurationStore _config;
    private readonly ISchemaDiscoveryService _discovery;

    public OrderSyncService(
        ITawlahApiClient api,
        IQueueStore queue,
        IMappingEngine mapping,
        IDriverRegistry drivers,
        IConnectorConfigurationStore config,
        ISchemaDiscoveryService discovery)
    {
        _api = api;
        _queue = queue;
        _mapping = mapping;
        _drivers = drivers;
        _config = config;
        _discovery = discovery;
    }

    public async Task ProcessQueuedItemAsync(QueuedOrder item, CancellationToken cancellationToken = default)
    {
        var order = JsonSerializer.Deserialize<TawlahOrder>(item.PayloadJson)
            ?? throw new InvalidOperationException("Invalid queued order payload.");
        await ProcessOrderAsync(order, cancellationToken);
    }

    public async Task ProcessOrderAsync(TawlahOrder order, CancellationToken cancellationToken = default)
    {
        var settings = _config.Load();
        if (settings.SimulationMode)
        {
            await _api.AcknowledgeAsync(order.Id, "pos_created", $"SIM-{order.Id}", cancellationToken: cancellationToken);
            return;
        }

        var driver = _drivers.GetDriver(settings.DriverId)
            ?? throw new InvalidOperationException($"Driver '{settings.DriverId}' not registered.");

        var metadata = await _discovery.DiscoverAsync(settings.SqlConnectionString, settings.DatabaseName, cancellationToken);
        var catalog = await _api.GetCatalogAsync(cancellationToken);
        var profile = _mapping.AutoMap(order, metadata, catalog);
        var context = new DriverContext
        {
            ConnectionString = settings.SqlConnectionString,
            DatabaseName = settings.DatabaseName,
            DryRun = settings.DryRun,
            Metadata = metadata
        };

        var result = await driver.CreateInvoiceAsync(context, order, profile, cancellationToken);
        if (!result.Success)
        {
            await _api.AcknowledgeAsync(order.Id, "failed", errorCode: result.ErrorCode, errorMessage: result.ErrorMessage, cancellationToken: cancellationToken);
            throw new InvalidOperationException(result.ErrorMessage ?? "Driver failed.");
        }

        await _api.AcknowledgeAsync(order.Id, "pos_created", result.Value?.PosReference, cancellationToken: cancellationToken);
    }

    public async Task IngestOrderAsync(TawlahOrder order, CancellationToken cancellationToken = default)
    {
        await _api.AcknowledgeAsync(order.Id, "received", cancellationToken: cancellationToken);
        await _queue.EnqueueAsync(order, cancellationToken);
    }
}
