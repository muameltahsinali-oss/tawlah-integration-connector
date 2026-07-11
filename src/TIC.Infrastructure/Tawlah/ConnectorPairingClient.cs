using System.Net.Http.Json;
using System.Text.Json;

namespace TIC.Infrastructure.Tawlah;

public sealed class ConnectorPairingClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    private readonly HttpClient _http;

    public ConnectorPairingClient(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task<PairingResult> PairAsync(string apiBaseUrl, string code, CancellationToken cancellationToken = default)
    {
        var baseUri = apiBaseUrl.TrimEnd('/') + "/";
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(baseUri + "pair"))
        {
            Content = JsonContent.Create(new
            {
                code = code.Trim().ToUpperInvariant(),
                machine_name = Environment.MachineName,
                driver = "speedo"
            })
        };

        using var response = await _http.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadFromJsonAsync<ApiEnvelope<PairingResultDto>>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("Invalid pairing response.");

        if (!response.IsSuccessStatusCode || !body.Ok)
        {
            throw new InvalidOperationException(body.Message ?? $"Pairing failed ({(int)response.StatusCode}).");
        }

        var data = body.Data ?? throw new InvalidOperationException("Empty pairing data.");
        return new PairingResult
        {
            ConnectorToken = data.ConnectorToken ?? string.Empty,
            MenuId = data.MenuId,
            MenuName = data.MenuName,
            ApiBaseUrl = data.ApiBaseUrl ?? apiBaseUrl,
            PusherKey = data.Pusher?.Key,
            PusherCluster = data.Pusher?.Cluster,
            Driver = data.Driver ?? "speedo"
        };
    }

    private sealed class ApiEnvelope<T>
    {
        public bool Ok { get; init; }
        public string? Message { get; init; }
        public T? Data { get; init; }
    }

    private sealed class PairingResultDto
    {
        public string? ConnectorToken { get; init; }
        public long MenuId { get; init; }
        public string? MenuName { get; init; }
        public string? ApiBaseUrl { get; init; }
        public string? Driver { get; init; }
        public PusherDto? Pusher { get; init; }
    }

    private sealed class PusherDto
    {
        public string? Key { get; init; }
        public string? Cluster { get; init; }
    }
}

public sealed class PairingResult
{
    public required string ConnectorToken { get; init; }
    public long MenuId { get; init; }
    public string? MenuName { get; init; }
    public required string ApiBaseUrl { get; init; }
    public string? PusherKey { get; init; }
    public string? PusherCluster { get; init; }
    public string Driver { get; init; } = "speedo";
}
