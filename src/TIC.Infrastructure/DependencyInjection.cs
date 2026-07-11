using Microsoft.Extensions.DependencyInjection;
using TIC.Application.Orders;
using TIC.Application.Simulation;
using TIC.Core.Abstractions;
using TIC.Drivers;
using TIC.Infrastructure.Configuration;
using TIC.Infrastructure.Discovery;
using TIC.Infrastructure.Health;
using TIC.Infrastructure.Ipc;
using TIC.Infrastructure.Mapping;
using TIC.Infrastructure.Queue;
using TIC.Infrastructure.Realtime;
using TIC.Infrastructure.Tawlah;

namespace TIC.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddTicInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IConnectorConfigurationStore, ConnectorConfigurationStore>();
        services.AddSingleton<IQueueStore, SqliteQueueStore>();
        services.AddSingleton<ISchemaDiscoveryService, SchemaDiscoveryService>();
        services.AddSingleton<ICompatibilityReporter, CompatibilityReporter>();
        services.AddSingleton<IMappingEngine, MappingEngine>();
        services.AddSingleton<IHealthMonitor, HealthMonitor>();
        services.AddSingleton<NamedPipeIpcClient>();
        services.AddSingleton<OrderSyncService>();
        services.AddSingleton<SimulationOrderGenerator>();

        services.AddSingleton<IRealtimeTransport, PollingRealtimeTransport>();
        services.AddSingleton<PusherRealtimeTransport>();

        services.AddHttpClient<ITawlahApiClient, TawlahApiClient>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
        });

        return services;
    }

    public static IServiceCollection AddTicDriver<TDriver>(this IServiceCollection services)
        where TDriver : class, IDriver
    {
        services.AddSingleton<IDriver, TDriver>();
        services.AddSingleton<IDriverRegistry, DriverRegistry>();
        return services;
    }
}
