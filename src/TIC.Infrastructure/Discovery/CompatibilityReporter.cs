using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Discovery;

public sealed class CompatibilityReporter : ICompatibilityReporter
{
    public CompatibilityReport BuildReport(DatabaseMetadata metadata, DriverHealth? driverHealth = null)
    {
        var checks = new List<CompatibilityCheck>
        {
            new() { Name = "SQL Server Found", Passed = !string.IsNullOrWhiteSpace(metadata.ServerVersion), Weight = 15, Detail = metadata.ServerVersion },
            new() { Name = "Restaurant Database Found", Passed = !string.IsNullOrWhiteSpace(metadata.DatabaseName), Weight = 15, Detail = metadata.DatabaseName },
            new() { Name = "Invoice Entity Detected", Passed = metadata.SemanticMatches.Any(m => m.EntityType == "Invoice"), Weight = 20, Detail = DescribeMatch(metadata, "Invoice") },
            new() { Name = "Invoice Line Entity Detected", Passed = metadata.SemanticMatches.Any(m => m.EntityType == "InvoiceLine"), Weight = 15, Detail = DescribeMatch(metadata, "InvoiceLine") },
            new() { Name = "Product Entity Detected", Passed = metadata.SemanticMatches.Any(m => m.EntityType == "Product"), Weight = 10, Detail = DescribeMatch(metadata, "Product") },
            new() { Name = "Customer Entity Detected", Passed = metadata.SemanticMatches.Any(m => m.EntityType == "Customer"), Weight = 10, Detail = DescribeMatch(metadata, "Customer") },
            new() { Name = "Execution Path Available", Passed = metadata.PreferredExecutionPlan is { Strategy: not "Blocked", Confidence: >= 0.5 }, Weight = 10, Detail = metadata.PreferredExecutionPlan?.Strategy },
            new() { Name = "Driver Health", Passed = driverHealth?.Status is HealthStatus.Healthy or HealthStatus.Degraded, Weight = 5, Detail = driverHealth?.Message }
        };

        var totalWeight = checks.Sum(c => c.Weight);
        var earned = checks.Where(c => c.Passed).Sum(c => c.Weight);
        var percent = totalWeight == 0 ? 0 : Math.Round(earned / totalWeight * 100, 1);

        return new CompatibilityReport
        {
            SqlServerStatus = string.IsNullOrWhiteSpace(metadata.ServerVersion) ? HealthStatus.Unhealthy : HealthStatus.Healthy,
            SqlServerVersion = metadata.ServerVersion,
            DatabaseName = metadata.DatabaseName,
            DatabaseFound = !string.IsNullOrWhiteSpace(metadata.DatabaseName),
            Checks = checks,
            CompatibilityPercent = percent,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    private static string? DescribeMatch(DatabaseMetadata metadata, string entityType)
    {
        var match = metadata.SemanticMatches.FirstOrDefault(m => m.EntityType == entityType);
        return match is null ? null : $"{match.ObjectType} {match.Schema}.{match.Name} ({match.Confidence:P0})";
    }
}
