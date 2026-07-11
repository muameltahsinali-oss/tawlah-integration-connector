using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using TIC.Shared;

namespace TIC.Infrastructure.Ipc;

public sealed class NamedPipeIpcServer : IAsyncDisposable
{
    private readonly Func<IpcRequest, Task<IpcResponse>> _handler;
    private CancellationTokenSource? _cts;
    private Task? _listenTask;

    public NamedPipeIpcServer(Func<IpcRequest, Task<IpcResponse>> handler)
    {
        _handler = handler;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _listenTask = Task.Run(() => ListenLoopAsync(_cts.Token));
    }

    private async Task ListenLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await using var server = new NamedPipeServerStream(
                TicConstants.PipeName,
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous);

            try
            {
                await server.WaitForConnectionAsync(cancellationToken);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                var request = JsonSerializer.Deserialize<IpcRequest>(line) ?? new IpcRequest { Command = IpcCommand.GetStatus };
                var response = await _handler(request);
                await writer.WriteLineAsync(JsonSerializer.Serialize(response));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Continue accepting connections.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts?.Cancel();
        if (_listenTask is not null)
        {
            try { await _listenTask; } catch { /* ignore */ }
        }
        _cts?.Dispose();
    }
}

public sealed class NamedPipeIpcClient
{
    public async Task<IpcResponse> SendAsync(IpcRequest request, CancellationToken cancellationToken = default)
    {
        using var client = new NamedPipeClientStream(".", TicConstants.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(5000, cancellationToken);
        using var writer = new StreamWriter(client, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, Encoding.UTF8, leaveOpen: true);
        await writer.WriteLineAsync(JsonSerializer.Serialize(request));
        var line = await reader.ReadLineAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(line))
        {
            return new IpcResponse { Success = false, Error = "Empty IPC response." };
        }

        return JsonSerializer.Deserialize<IpcResponse>(line) ?? new IpcResponse { Success = false, Error = "Invalid IPC response." };
    }
}
