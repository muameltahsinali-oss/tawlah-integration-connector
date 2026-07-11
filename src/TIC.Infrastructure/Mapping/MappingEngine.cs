using System.Text.Json;
using TIC.Core.Abstractions;

namespace TIC.Infrastructure.Mapping;

public sealed class MappingEngine : IMappingEngine
{
    private readonly IConnectorConfigurationStore _config;

    public MappingEngine(IConnectorConfigurationStore config)
    {
        _config = config;
    }

    public MappingProfile LoadProfile()
    {
        var path = Path.Combine(_config.DataDirectory, "mapping.profile.json");
        if (!File.Exists(path))
        {
            return new MappingProfile();
        }

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<MappingProfile>(json) ?? new MappingProfile();
    }

    public void SaveProfile(MappingProfile profile)
    {
        var path = Path.Combine(_config.DataDirectory, "mapping.profile.json");
        File.WriteAllText(path, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
    }

    public MappingProfile AutoMap(TawlahOrder order, DatabaseMetadata metadata, IReadOnlyList<CatalogItem> catalog)
    {
        var profile = LoadProfile();
        foreach (var line in order.Items)
        {
            if (line.ItemId is null)
            {
                continue;
            }

            var key = line.ItemId.Value.ToString();
            if (profile.ProductMappings.ContainsKey(key))
            {
                continue;
            }

            var catalogItem = catalog.FirstOrDefault(c => c.Id == line.ItemId.Value);
            if (catalogItem is not null)
            {
                var productMatch = metadata.SemanticMatches.FirstOrDefault(m => m.EntityType == "Product");
                if (productMatch is not null)
                {
                    profile.ProductMappings[key] = key;
                }
            }
        }

        profile.FieldMappings.TryAdd("customer_name", "CustomerName");
        profile.FieldMappings.TryAdd("phone", "Phone");
        profile.FieldMappings.TryAdd("total", "Total");
        profile.FieldMappings.TryAdd("customer_note", "Notes");
        return profile;
    }

    public Dictionary<string, object?> MapOrderToParameters(TawlahOrder order, MappingProfile profile, DatabaseMetadata metadata)
    {
        var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["CustomerName"] = order.CustomerName,
            ["Phone"] = order.Phone ?? string.Empty,
            ["Total"] = order.Total ?? order.Items.Sum(i => i.LineTotal ?? 0),
            ["Notes"] = order.CustomerNote ?? string.Empty,
            ["FulfillmentType"] = order.FulfillmentType,
            ["TawlahOrderId"] = order.Id,
            ["TableId"] = profile.DefaultTableId,
            ["CaptainId"] = profile.DefaultCaptainId
        };

        foreach (var (source, target) in profile.FieldMappings)
        {
            parameters[target] = source switch
            {
                "customer_name" => order.CustomerName,
                "phone" => order.Phone,
                "total" => order.Total,
                "customer_note" => order.CustomerNote,
                _ => parameters.GetValueOrDefault(target)
            };
        }

        return parameters;
    }
}
