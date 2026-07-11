namespace TIC.Shared;

public static class TicConstants
{
    public const string ServiceName = "TawlahIntegrationConnector";
    public const string ServiceDisplayName = "Tawlah Integration Connector";
    public const string PipeName = "Tawlah.TIC.IPC";
    public const string Version = "1.0.0";
    public const string CompanyDataFolder = "Tawlah\\TIC";
}

public enum IpcCommand
{
    GetStatus,
    TestConnections,
    RunCompatibilityReport,
    GetRecentLogs,
    RestartSync,
    ExportDiagnostics
}

public sealed class IpcRequest
{
    public IpcCommand Command { get; init; }
    public int LogLineCount { get; init; } = 200;
}

public sealed class IpcResponse
{
    public bool Success { get; init; }
    public string? Error { get; init; }
    public SystemStatusDto? Status { get; init; }
    public string? CompatibilityReportJson { get; init; }
    public IReadOnlyList<string>? LogLines { get; init; }
    public string? DiagnosticsBundlePath { get; init; }
}

public sealed class SystemStatusDto
{
    public string ServiceStatus { get; init; } = "Unknown";
    public string ApiStatus { get; init; } = "Unknown";
    public string SqlStatus { get; init; } = "Unknown";
    public string DriverStatus { get; init; } = "Unknown";
    public string SyncStatus { get; init; } = "Unknown";
    public int QueueDepth { get; init; }
    public string? CurrentRestaurant { get; init; }
    public string Version { get; init; } = TicConstants.Version;
    public bool IsConfigured { get; init; }
    public bool SimulationMode { get; init; }
}
