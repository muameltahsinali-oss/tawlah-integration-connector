# SQL Discovery Guide

TIC inspects SQL Server metadata at runtime. **No Speedo table or procedure names are hardcoded.**

## Pipeline

1. Enumerate SQL instances (`SqlDataSourceEnumerator` + wizard override)
2. Rank databases by invoice/sale semantic density
3. Inventory tables, views, columns, PKs, FKs, triggers, procedures
4. Analyze procedure parameters and `OBJECT_DEFINITION` dependencies
5. Score objects with English + Arabic token dictionary
6. Build execution plan and compatibility report

## Semantic entities

Invoice, InvoiceLine, Customer, Product, Payment, Table, Captain, Kitchen, Inventory, Branch

## Compatibility report

Generated from Tray or IPC. Example checks:

- SQL Server version
- Database detected
- Invoice / line / product / customer entities
- Execution path (SP vs DirectSql vs Blocked)
- Driver health

Overall % = weighted pass ratio.

## Cache

Results stored in `%ProgramData%\Tawlah\TIC\metadata\{fingerprint}.json` for faster startup.

## Live validation

Set environment variable before integration tests:

```
TIC_SPEEDO_CONNECTION_STRING=Server=...;Database=...;...
```
