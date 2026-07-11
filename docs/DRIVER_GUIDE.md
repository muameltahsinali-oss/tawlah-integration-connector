# Driver Guide

## IDriver contract

Implement in `TIC.{Vendor}` project:

- `DiscoverAsync` — optional vendor-specific enrichment atop shared discovery
- `ValidateAsync` — pre-flight compatibility check
- `CreateInvoiceAsync` — write order to POS
- `GetHealthAsync` — SQL connectivity

Register in Windows Service host:

```csharp
builder.Services.AddTicDriver<AlBayanDriver>();
```

## Speedo driver

Uses shared `SchemaDiscoveryService` — no hardcoded table names. Execution priority:

1. Stored procedure with semantic score ≥ 0.55
2. Header/detail direct SQL insert (transactional)
3. Blocked — operator must resolve via mapping overrides or schema compatibility

## Adding AlBayan / Oracle / SAP / Odoo

1. Create `TIC.AlBayan` class library referencing `TIC.Core` + `TIC.Drivers`
2. Implement `IDriver` with vendor-specific execution if discovery is insufficient
3. Add WiX installer feature component
4. Document required SQL permissions in compatibility report
