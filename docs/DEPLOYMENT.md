# Deployment Guide

## Prerequisites

- Windows 10/11 or Windows Server 2019+
- [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)
- SQL Server access to Speedo database (`db_datareader`, `db_datawriter`, `EXECUTE` on discovered procedures)
- Outbound HTTPS to `api.tawlah.rest`
- Pusher outbound (optional, falls back to polling)

## Manual install (development)

```powershell
# Publish
dotnet publish src/TIC.WindowsService/TIC.WindowsService.csproj -c Release -o C:\Tawlah\TIC\Service
dotnet publish src/TIC.Tray/TIC.Tray.csproj -c Release -o C:\Tawlah\TIC\Tray

# Register service (elevated PowerShell)
sc.exe create TawlahIntegrationConnector binPath= "C:\Tawlah\TIC\Service\TIC.WindowsService.exe" start= auto
sc.exe failure TawlahIntegrationConnector reset= 86400 actions= restart/60000/restart/60000/restart/60000
sc.exe start TawlahIntegrationConnector

# Tray startup shortcut
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut("$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Startup\Tawlah TIC.lnk")
$shortcut.TargetPath = "C:\Tawlah\TIC\Tray\TIC.Tray.exe"
$shortcut.Save()
```

## MSI install

Run `installer/build-installer.ps1` (requires WiX Toolset v4 CLI `wix` on PATH).

Silent install:

```powershell
msiexec /i TawlahIntegrationConnector.msi /quiet INSTALLSERVICE=1
```

## SQL permissions

Grant the service account:

```sql
CREATE LOGIN [DOMAIN\TawlahTIC] FROM WINDOWS;
USE [Restaurant_DB];
CREATE USER [TawlahTIC] FOR LOGIN [DOMAIN\TawlahTIC];
ALTER ROLE db_datareader ADD MEMBER [TawlahTIC];
ALTER ROLE db_datawriter ADD MEMBER [TawlahTIC];
-- Grant EXECUTE on discovered procedures after compatibility report
```

## Firewall

Allow outbound TCP 443 to Tawlah API and Pusher cluster.
