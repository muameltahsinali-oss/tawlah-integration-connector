# Configuration Guide

Configuration is stored in `%ProgramData%\Tawlah\TIC\`.

| File | Content |
|------|---------|
| `connector.settings.json` | Non-secret settings (menu ID, API URL, driver, flags) |
| `connector.secrets.bin` | DPAPI-encrypted connector token and SQL connection string |
| `mapping.profile.json` | Product/field mapping overrides |
| `queue.db` | Persistent order queue |
| `metadata/*.json` | Cached SQL discovery results |
| `logs/tic-*.log` | Serilog rolling logs |

## First-run wizard (Tray)

Collects: Menu ID, Connector Token, API URL, SQL connection, database name, simulation mode.

## Backup

Copy the entire `%ProgramData%\Tawlah\TIC\` folder. Restore on the same machine to preserve DPAPI secrets.

## Export / import

Use Tray → Settings to re-enter values on a new machine. Connector token can be rotated from Tawlah dashboard:

`POST /api/connector/v1/installations/{id}/rotate-token`

## Simulation mode

When enabled, orders are acknowledged without writing to Speedo. Use for staging validation.

## Dry run

Set `DryRun: true` in settings — SQL transactions are rolled back after successful execution.
