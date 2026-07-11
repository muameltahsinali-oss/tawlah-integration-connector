# Tawlah Integration Connector (TIC)

Production Windows connector that bridges **Tawlah** online orders to local POS systems (first driver: **Speedo IraqSoft**).

## Components

| Component | Description |
|-----------|-------------|
| `TIC.WindowsService` | Background sync service (orders, queue, health) |
| `TIC.Tray` | System tray dashboard, wizard, diagnostics |
| `TIC.Speedo` | Metadata-driven Speedo SQL driver |
| `Tawlah Connector API` | Backend in `sufrahlogic` (`/api/connector/v1`) |

## Quick start

1. Provision connector in Tawlah dashboard (owner token):
   - `POST /api/connector/v1/installations` with `{ menu_id, name, driver: "speedo" }`
2. Install .NET 8 Desktop Runtime on the restaurant PC.
3. Build or install TIC MSI (see [DEPLOYMENT.md](docs/DEPLOYMENT.md)).
4. Run **TIC Tray** first-run wizard: Menu ID, connector token, SQL connection.
5. Start Windows Service `TawlahIntegrationConnector`.

Data directory: `%ProgramData%\Tawlah\TIC\`

## Build

```powershell
dotnet build TIC.sln -c Release
dotnet publish src/TIC.WindowsService/TIC.WindowsService.csproj -c Release -o publish/service
dotnet publish src/TIC.Tray/TIC.Tray.csproj -c Release -o publish/tray
```

## Tests

```powershell
dotnet test tests/TIC.Tests/TIC.Tests.csproj
$env:TIC_SPEEDO_CONNECTION_STRING="Server=.;Database=SpeedoDB;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test tests/TIC.Tests/TIC.Tests.csproj --filter LiveSpeedo
```

## Documentation

- [Architecture](docs/ARCHITECTURE.md)
- [Deployment](docs/DEPLOYMENT.md)
- [Configuration](docs/CONFIGURATION.md)
- [Driver guide](docs/DRIVER_GUIDE.md)
- [SQL discovery](docs/SQL_DISCOVERY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Connector API contract](docs/tawlah-connector-api.yaml)
