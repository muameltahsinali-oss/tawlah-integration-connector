using TIC.Core.Abstractions;

namespace TIC.Application.Simulation;

public sealed class SimulationOrderGenerator
{
    public TawlahOrder CreateSample(long menuId)
    {
        return new TawlahOrder
        {
            Id = Random.Shared.NextInt64(100000, 999999),
            MenuId = menuId,
            TrackingId = Guid.NewGuid().ToString("N")[..12],
            Status = "submitted",
            FulfillmentType = "counter_pickup",
            CustomerName = "Simulation Guest",
            Phone = "07700000000",
            CustomerNote = "TIC simulation order",
            Total = 25,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
            Items = new[]
            {
                new TawlahOrderLine { ItemId = 1, Name = "Test Item", Quantity = 2, LineTotal = 25, UnitPrice = 12.5m }
            }
        };
    }
}
