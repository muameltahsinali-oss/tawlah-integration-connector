namespace TIC.Core.Abstractions;

public interface IDriver
{
    string DriverId { get; }
    string DisplayName { get; }
    DriverCapabilities Capabilities { get; }
    Task<DriverMetadata> DiscoverAsync(DriverContext context, CancellationToken cancellationToken = default);
    Task<DriverHealth> GetHealthAsync(DriverContext context, CancellationToken cancellationToken = default);
    Task<DriverResult<PosInvoiceResult>> CreateInvoiceAsync(DriverContext context, TawlahOrder order, MappingProfile mapping, CancellationToken cancellationToken = default);
    Task<DriverResult<bool>> ValidateAsync(DriverContext context, CancellationToken cancellationToken = default);
}
