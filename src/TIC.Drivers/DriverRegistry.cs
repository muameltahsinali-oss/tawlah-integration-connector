using TIC.Core.Abstractions;

namespace TIC.Drivers;

public sealed class DriverRegistry : IDriverRegistry
{
    private readonly Dictionary<string, IDriver> _drivers;

    public DriverRegistry(IEnumerable<IDriver> drivers)
    {
        _drivers = drivers.ToDictionary(d => d.DriverId, StringComparer.OrdinalIgnoreCase);
    }

    public IDriver? GetDriver(string driverId) =>
        _drivers.TryGetValue(driverId, out var driver) ? driver : null;

    public IReadOnlyList<IDriver> GetAll() => _drivers.Values.ToList();
}
