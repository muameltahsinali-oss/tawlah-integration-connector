using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Configuration;

public sealed class ConnectorConfigurationStore : IConnectorConfigurationStore
{
    private readonly string _dataDir;
    private readonly string _settingsPath;
    private readonly string _secretsPath;

    public ConnectorConfigurationStore()
    {
        _dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Tawlah", "TIC");
        Directory.CreateDirectory(_dataDir);
        _settingsPath = Path.Combine(_dataDir, "connector.settings.json");
        _secretsPath = Path.Combine(_dataDir, "connector.secrets.bin");
    }

    public string DataDirectory => _dataDir;

    public bool IsConfigured
    {
        get
        {
            var settings = Load();
            return settings.MenuId > 0
                && !string.IsNullOrWhiteSpace(settings.ConnectorToken)
                && !string.IsNullOrWhiteSpace(settings.SqlConnectionString);
        }
    }

    public ConnectorSettings Load()
    {
        var settings = new ConnectorSettings();
        if (File.Exists(_settingsPath))
        {
            var json = File.ReadAllText(_settingsPath);
            var loaded = JsonSerializer.Deserialize<ConnectorSettings>(json);
            if (loaded is not null)
            {
                settings = loaded;
            }
        }

        settings.ConnectorToken = LoadSecret("connector_token") ?? settings.ConnectorToken;
        settings.SqlConnectionString = LoadSecret("sql_connection") ?? settings.SqlConnectionString;
        return settings;
    }

    public void Save(ConnectorSettings settings)
    {
        var token = settings.ConnectorToken;
        var sql = settings.SqlConnectionString;
        var publicSettings = new ConnectorSettings
        {
            MenuId = settings.MenuId,
            ApiBaseUrl = settings.ApiBaseUrl,
            DriverId = settings.DriverId,
            DatabaseName = settings.DatabaseName,
            SimulationMode = settings.SimulationMode,
            DryRun = settings.DryRun,
            IngestStatuses = settings.IngestStatuses,
            PusherKey = settings.PusherKey,
            PusherCluster = settings.PusherCluster,
            ConnectorToken = string.Empty,
            SqlConnectionString = string.Empty
        };

        File.WriteAllText(_settingsPath, JsonSerializer.Serialize(publicSettings, new JsonSerializerOptions { WriteIndented = true }));
        SaveSecret("connector_token", token);
        SaveSecret("sql_connection", sql);
    }

    private void SaveSecret(string key, string value)
    {
        var map = LoadSecretMap();
        map[key] = value;
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(map));
        var protectedBytes = ProtectedData.Protect(bytes, null, DataProtectionScope.LocalMachine);
        File.WriteAllBytes(_secretsPath, protectedBytes);
    }

    private string? LoadSecret(string key)
    {
        var map = LoadSecretMap();
        return map.TryGetValue(key, out var value) ? value : null;
    }

    private Dictionary<string, string> LoadSecretMap()
    {
        if (!File.Exists(_secretsPath))
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var protectedBytes = File.ReadAllBytes(_secretsPath);
        var bytes = ProtectedData.Unprotect(protectedBytes, null, DataProtectionScope.LocalMachine);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(bytes) ?? new Dictionary<string, string>(StringComparer.Ordinal);
    }
}
