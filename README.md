# Tawlah Integration Connector (TIC)

Production Windows connector that bridges **Tawlah** online orders to local POS systems (first driver: **Speedo IraqSoft**).

## Components

| Component | Description |
|-----------|-------------|
| `TIC.WindowsService` | Background sync service (orders, queue, health) |
| `TIC.Tray` | System tray dashboard, Arabic setup wizard, diagnostics |
| `TIC.Speedo` | Metadata-driven Speedo SQL driver |
| Tawlah Connector API | Backend in `sufrahlogic` (`/api/connector/v1`) |

## Quick start (restaurant — 3–5 minutes)

1. **Tawlah dashboard** → Settings → **Speedo connector** → **Create pairing code**
2. On the restaurant PC, download and install **TawlahIntegrationConnector.msi** from the same page  
   ([latest release](https://github.com/muameltahsinali-oss/tawlah-integration-connector/releases/latest/download/TawlahIntegrationConnector.msi))
3. The Arabic setup wizard opens automatically:
   - Enter pairing code
   - Auto-discover SQL Server / Speedo database
   - Test API + SQL
   - Install & start Windows Service (UAC once)
4. When ready for production: tray menu → **Go Live** (disable simulation mode)

No manual `.NET` install, `menu_id`, or connector token required.

Data directory: `%ProgramData%\Tawlah\TIC\`

See also: [Quick start (Arabic)](docs/QUICKSTART_AR.md)

## Download

| Channel | URL |
|---------|-----|
| GitHub Release (MSI) | `releases/latest/download/TawlahIntegrationConnector.msi` |
| Tawlah dashboard | Settings → Speedo connector → Download installer |

## Build (developers)

```powershell
dotnet build TIC.sln -c Release
./installer/build-installer.ps1 -Configuration Release
```

Requires [WiX Toolset](https://wixtoolset.org/) v5+ on PATH.

## Tests

```powershell
dotnet test tests/TIC.Tests/TIC.Tests.csproj
$env:TIC_SPEEDO_CONNECTION_STRING="Server=.;Database=SpeedoDB;Trusted_Connection=True;TrustServerCertificate=True"
dotnet test tests/TIC.Tests/TIC.Tests.csproj --filter LiveSpeedo
```

## Documentation

- [Quick start (Arabic)](docs/QUICKSTART_AR.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Deployment](docs/DEPLOYMENT.md)
- [Configuration](docs/CONFIGURATION.md)
- [Driver guide](docs/DRIVER_GUIDE.md)
- [SQL discovery](docs/SQL_DISCOVERY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md)
- [Connector API contract](docs/tawlah-connector-api.yaml)
