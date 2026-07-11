namespace TIC.Core.Abstractions;

public sealed class TawlahOrder
{
    public long Id { get; init; }
    public long MenuId { get; init; }
    public string? TrackingId { get; init; }
    public required string Status { get; init; }
    public required string FulfillmentType { get; init; }
    public string CustomerName { get; init; } = string.Empty;
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public string? CustomerNote { get; init; }
    public decimal? Total { get; init; }
    public decimal? DeliveryFee { get; init; }
    public Dictionary<string, object?>? PricingSnapshot { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
    public DateTimeOffset? UpdatedAt { get; init; }
    public IReadOnlyList<TawlahOrderLine> Items { get; init; } = Array.Empty<TawlahOrderLine>();
}

public sealed class TawlahOrderLine
{
    public long? ItemId { get; init; }
    public required string Name { get; init; }
    public int Quantity { get; init; }
    public decimal? LineTotal { get; init; }
    public decimal? UnitPrice { get; init; }
}

public sealed class PosInvoiceResult
{
    public required string PosReference { get; init; }
    public string? ExecutionPath { get; init; }
}

public sealed class QueuedOrder
{
    public long Id { get; init; }
    public long TawlahOrderId { get; init; }
    public required string PayloadJson { get; init; }
    public QueueItemStatus Status { get; init; }
    public int AttemptCount { get; init; }
    public string? LastError { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public string? IdempotencyKey { get; init; }
}

public enum QueueItemStatus
{
    Pending,
    Processing,
    Succeeded,
    DeadLetter
}

public sealed class MappingProfile
{
    public Dictionary<string, string> FieldMappings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> ProductMappings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string? DefaultTableId { get; init; }
    public string? DefaultCaptainId { get; init; }
}
