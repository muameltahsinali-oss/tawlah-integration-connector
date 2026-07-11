using System.Text.Json;
using PusherClient;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Realtime;

public sealed class PusherRealtimeTransport : IRealtimeTransport
{
    private readonly IConnectorConfigurationStore _config;
    private readonly ITawlahApiClient _api;
    private Pusher? _pusher;
    private Channel? _channel;

    public PusherRealtimeTransport(IConnectorConfigurationStore config, ITawlahApiClient api)
    {
        _config = config;
        _api = api;
    }

    public string TransportName => "Pusher";
    public bool IsConnected => _pusher is not null && _channel is not null;

    public async Task StartAsync(Func<TawlahOrder, Task> onOrder, CancellationToken cancellationToken = default)
    {
        var settings = _config.Load();
        if (string.IsNullOrWhiteSpace(settings.PusherKey) || string.IsNullOrWhiteSpace(settings.PusherCluster))
        {
            throw new InvalidOperationException("Pusher is not configured.");
        }

        var auth = await _api.VerifyAsync(cancellationToken);
        var options = new PusherOptions
        {
            Cluster = settings.PusherCluster,
            Encrypted = true,
            Authorizer = new ConnectorAuthorizer(settings)
        };

        _pusher = new Pusher(settings.PusherKey, options);
        _pusher.ConnectionStateChanged += (_, args) => { _ = args; };
        _pusher.Error += (_, args) => { _ = args; };
        await _pusher.ConnectAsync();

        _channel = await _pusher.SubscribeAsync($"private-orders.{auth.MenuId}");
        _channel.Bind("order.created", async data =>
        {
            var order = ParseOrder(data);
            if (order is not null) await onOrder(order);
        });
        _channel.Bind("order.updated", async data =>
        {
            var order = ParseOrder(data);
            if (order is not null) await onOrder(order);
        });
        _channel.Bind("order.status_updated", async data =>
        {
            var order = ParseOrder(data);
            if (order is not null) await onOrder(order);
        });
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_pusher is not null)
        {
            await _pusher.DisconnectAsync();
        }

        _channel = null;
        _pusher = null;
    }

    private static TawlahOrder? ParseOrder(dynamic data)
    {
        try
        {
            var json = data?.ToString();
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("order", out JsonElement orderElement))
            {
                return JsonSerializer.Deserialize<TawlahOrder>(orderElement.GetRawText());
            }

            return JsonSerializer.Deserialize<TawlahOrder>(json);
        }
        catch
        {
            return null;
        }
    }

    private sealed class ConnectorAuthorizer : IAuthorizer
    {
        private readonly ConnectorSettings _settings;

        public ConnectorAuthorizer(ConnectorSettings settings)
        {
            _settings = settings;
        }

        public string Authorize(string channelName, string socketId)
        {
            using var client = new HttpClient { BaseAddress = new Uri(_settings.ApiBaseUrl.TrimEnd('/') + "/") };
            client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Connector", _settings.ConnectorToken);
            var content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["channel_name"] = channelName,
                ["socket_id"] = socketId
            });
            var response = client.PostAsync("broadcasting/auth", content).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            return response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }
    }
}
