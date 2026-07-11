using System.Text.Json;
using Microsoft.Data.Sqlite;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Queue;

public sealed class SqliteQueueStore : IQueueStore
{
    private readonly string _dbPath;

    public SqliteQueueStore(IConnectorConfigurationStore config)
    {
        _dbPath = Path.Combine(config.DataDirectory, "queue.db");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS queue_items (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                tawlah_order_id INTEGER NOT NULL,
                payload_json TEXT NOT NULL,
                status TEXT NOT NULL,
                attempt_count INTEGER NOT NULL DEFAULT 0,
                last_error TEXT,
                idempotency_key TEXT,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS idx_queue_idempotency ON queue_items(idempotency_key);
            CREATE INDEX IF NOT EXISTS idx_queue_status ON queue_items(status, updated_at);
            """;
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<long> EnqueueAsync(TawlahOrder order, CancellationToken cancellationToken = default)
    {
        var key = $"{order.Id}:{order.UpdatedAt:O}";
        if (await ExistsAsync(order.Id, key, cancellationToken))
        {
            return 0;
        }

        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO queue_items (tawlah_order_id, payload_json, status, attempt_count, idempotency_key, created_at, updated_at)
            VALUES ($orderId, $payload, 'Pending', 0, $key, $now, $now);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$orderId", order.Id);
        cmd.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(order));
        cmd.Parameters.AddWithValue("$key", key);
        var now = DateTimeOffset.UtcNow.ToString("O");
        cmd.Parameters.AddWithValue("$now", now);
        var id = (long)(await cmd.ExecuteScalarAsync(cancellationToken) ?? 0L);
        return id;
    }

    public async Task<QueuedOrder?> DequeueNextAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        var select = connection.CreateCommand();
        select.Transaction = (SqliteTransaction)tx;
        select.CommandText = """
            SELECT id, tawlah_order_id, payload_json, status, attempt_count, last_error, idempotency_key, created_at, updated_at
            FROM queue_items WHERE status = 'Pending' ORDER BY created_at LIMIT 1;
            """;
        await using var reader = await select.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        var item = Map(reader);
        await reader.CloseAsync();

        var update = connection.CreateCommand();
        update.Transaction = (SqliteTransaction)tx;
        update.CommandText = "UPDATE queue_items SET status='Processing', attempt_count=attempt_count+1, updated_at=$now WHERE id=$id";
        update.Parameters.AddWithValue("$id", item.Id);
        update.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await update.ExecuteNonQueryAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new QueuedOrder
        {
            Id = item.Id,
            TawlahOrderId = item.TawlahOrderId,
            PayloadJson = item.PayloadJson,
            Status = QueueItemStatus.Processing,
            AttemptCount = item.AttemptCount + 1,
            LastError = item.LastError,
            IdempotencyKey = item.IdempotencyKey,
            CreatedAt = item.CreatedAt,
            UpdatedAt = item.UpdatedAt
        };
    }

    public async Task MarkSucceededAsync(long queueId, CancellationToken cancellationToken = default)
    {
        await UpdateStatusAsync(queueId, QueueItemStatus.Succeeded, null, cancellationToken);
    }

    public async Task MarkFailedAsync(long queueId, string error, bool deadLetter, CancellationToken cancellationToken = default)
    {
        await UpdateStatusAsync(queueId, deadLetter ? QueueItemStatus.DeadLetter : QueueItemStatus.Pending, error, cancellationToken);
    }

    public async Task<bool> ExistsAsync(long orderId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM queue_items WHERE idempotency_key = $key OR (tawlah_order_id = $orderId AND status IN ('Succeeded','Processing'))";
        cmd.Parameters.AddWithValue("$key", idempotencyKey);
        cmd.Parameters.AddWithValue("$orderId", orderId);
        var count = (long)(await cmd.ExecuteScalarAsync(cancellationToken) ?? 0L);
        return count > 0;
    }

    public async Task<int> GetPendingCountAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM queue_items WHERE status IN ('Pending','Processing')";
        return (int)(long)(await cmd.ExecuteScalarAsync(cancellationToken) ?? 0L);
    }

    private async Task UpdateStatusAsync(long queueId, QueueItemStatus status, string? error, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection($"Data Source={_dbPath}");
        await connection.OpenAsync(cancellationToken);
        var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE queue_items SET status=$status, last_error=$error, updated_at=$now WHERE id=$id";
        cmd.Parameters.AddWithValue("$id", queueId);
        cmd.Parameters.AddWithValue("$status", status.ToString());
        cmd.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static QueuedOrder Map(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt64(0),
        TawlahOrderId = reader.GetInt64(1),
        PayloadJson = reader.GetString(2),
        Status = Enum.Parse<QueueItemStatus>(reader.GetString(3)),
        AttemptCount = reader.GetInt32(4),
        LastError = reader.IsDBNull(5) ? null : reader.GetString(5),
        IdempotencyKey = reader.IsDBNull(6) ? null : reader.GetString(6),
        CreatedAt = DateTimeOffset.Parse(reader.GetString(7)),
        UpdatedAt = DateTimeOffset.Parse(reader.GetString(8))
    };
}
