using TIC.Core.Abstractions;
using TIC.Infrastructure.Discovery;

namespace TIC.Tests;

public class LiveSpeedoDiscoveryTests
{
    [Fact]
    public async Task Discover_live_speedo_database_when_configured()
    {
        var connectionString = Environment.GetEnvironmentVariable("TIC_SPEEDO_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return; // skipped when env not set
        }

        var store = new Infrastructure.Configuration.ConnectorConfigurationStore();
        var discovery = new SchemaDiscoveryService(store);
        var metadata = await discovery.DiscoverAsync(connectionString);
        var reporter = new CompatibilityReporter();
        var report = reporter.BuildReport(metadata);
        Assert.False(string.IsNullOrWhiteSpace(metadata.ServerVersion));
        Assert.NotEmpty(metadata.Tables);
        Assert.True(report.CompatibilityPercent >= 0);
    }
}
