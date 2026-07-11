using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Tawlah;

public sealed class TawlahApiClient : ITawlahApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };
    private readonly HttpClient _http;
    private readonly IConnectorConfigurationStore _config;
    private ConnectorSettings _settings = new();

    public TawlahApiClient(HttpClient http, IConnectorConfigurationStore config)
    {
        _http = http;
        _config = config;
    }

    public void RefreshSettings()
    {
        _settings = _config.Load();
        _http.BaseAddress = new Uri(_settings.ApiBaseUrl.TrimEnd('/') + "/");
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Connector", _settings.ConnectorToken);
    }

    public async Task<ConnectorAuthInfo> VerifyAsync(CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        using var response = await _http.PostAsync("auth/verify", null, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ApiEnvelope<ConnectorAuthInfoDto>>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Invalid verify response.");
        return new ConnectorAuthInfo
        {
            InstallationId = payload.Data.InstallationId,
            MenuId = payload.Data.MenuId,
            MenuName = payload.Data.MenuName,
            Driver = payload.Data.Driver ?? "speedo"
        };
    }

    public async Task<IReadOnlyList<TawlahOrder>> GetOrdersAsync(DateTimeOffset? since = null, CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        var url = $"menus/{_settings.MenuId}/orders";
        if (since is not null)
        {
            url += $"?since={Uri.EscapeDataString(since.Value.ToString("O"))}&status={string.Join(",", _settings.IngestStatuses)}";
        }
        else
        {
            url += $"?status={string.Join(",", _settings.IngestStatuses)}";
        }

        using var response = await _http.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ApiEnvelope<List<TawlahOrder>>>(JsonOptions, cancellationToken);
        return payload?.Data ?? new List<TawlahOrder>();
    }

    public async Task<TawlahOrder?> GetOrderAsync(long orderId, CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        using var response = await _http.GetAsync($"menus/{_settings.MenuId}/orders/{orderId}", cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var payload = await response.Content.ReadFromJsonAsync<ApiEnvelope<TawlahOrder>>(JsonOptions, cancellationToken);
        return payload?.Data;
    }

    public async Task AcknowledgeAsync(long orderId, string eventName, string? posReference = null, string? errorCode = null, string? errorMessage = null, CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        var body = new
        {
            @event = eventName,
            pos_reference = posReference,
            error_code = errorCode,
            error_message = errorMessage
        };
        using var response = await _http.PostAsJsonAsync($"menus/{_settings.MenuId}/orders/{orderId}/ack", body, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task SendHeartbeatAsync(object healthSnapshot, CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        var body = new
        {
            connector_version = TIC.Shared.TicConstants.Version,
            machine_fingerprint = Environment.MachineName,
            health = healthSnapshot
        };
        using var response = await _http.PostAsJsonAsync("heartbeat", body, cancellationToken);
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<CatalogItem>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        RefreshSettings();
        using var response = await _http.GetAsync($"menus/{_settings.MenuId}/catalog", cancellationToken);
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<ApiEnvelope<CatalogResponse>>(JsonOptions, cancellationToken);
        return payload?.Data.Items?.Select(i => new CatalogItem { Id = i.Id, Name = i.Name, Price = i.Price }).ToList()
            ?? new List<CatalogItem>();
    }

    private sealed class ApiEnvelope<T>
    {
        public bool Ok { get; init; }
        public T Data { get; init; } = default!;
    }

    private sealed class ConnectorAuthInfoDto
    {
        public long InstallationId { get; init; }
        public long MenuId { get; init; }
        public string? MenuName { get; init; }
        public string? Driver { get; init; }
    }

    private sealed class CatalogResponse
    {
        public List<CatalogItemDto> Items { get; init; } = new();
    }

    private sealed class CatalogItemDto
    {
        public long Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public decimal Price { get; init; }
    }
}
