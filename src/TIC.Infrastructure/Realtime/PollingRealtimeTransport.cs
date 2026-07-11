using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Realtime;

public sealed class PollingRealtimeTransport : IRealtimeTransport
{
    private readonly ITawlahApiClient _api;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public PollingRealtimeTransport(ITawlahApiClient api)
    {
        _api = api;
    }

    public string TransportName => "Polling";
    public bool IsConnected => _loop is { IsCompleted: false };

    public Task StartAsync(Func<TawlahOrder, Task> onOrder, CancellationToken cancellationToken = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = _cts.Token;
        DateTimeOffset? since = DateTimeOffset.UtcNow.AddMinutes(-30);
        _loop = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var orders = await _api.GetOrdersAsync(since, token);
                    foreach (var order in orders)
                    {
                        await onOrder(order);
                        if (order.UpdatedAt is not null && (since is null || order.UpdatedAt > since))
                        {
                            since = order.UpdatedAt;
                        }
                    }
                }
                catch
                {
                    // Retry on next interval.
                }

                await Task.Delay(TimeSpan.FromSeconds(8), token);
            }
        }, token);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        _cts?.Cancel();
        return Task.CompletedTask;
    }
}
