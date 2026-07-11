param(
    [string]$Configuration = "Release",
    [string]$OutputDir = "$PSScriptRoot\..\publish",
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$artifacts = Join-Path $root "artifacts"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null

$publishArgs = @(
    "-c", $Configuration,
    "-r", $Runtime,
    "--self-contained", "true",
    "/p:PublishSingleFile=false",
    "/p:IncludeNativeLibrariesForSelfExtract=true"
)

Write-Host "Publishing TIC service ($Configuration, $Runtime, self-contained)..."
dotnet publish "$root\src\TIC.WindowsService\TIC.WindowsService.csproj" @publishArgs -o "$OutputDir\service"

Write-Host "Publishing TIC tray ($Configuration, $Runtime, self-contained)..."
dotnet publish "$root\src\TIC.Tray\TIC.Tray.csproj" @publishArgs -o "$OutputDir\tray"

$wix = Get-Command wix -ErrorAction SilentlyContinue
if ($null -eq $wix) {
    Write-Warning "WiX CLI not found. Published to $OutputDir. Install WiX v4+ to build MSI."
    Write-Host "Manual service install: sc.exe create TawlahIntegrationConnector binPath= `"$OutputDir\service\TIC.WindowsService.exe`" start= auto"
    exit 0
}

$serviceDir = (Resolve-Path "$OutputDir\service").Path
$trayDir = (Resolve-Path "$OutputDir\tray").Path

Write-Host "Building MSI with WiX..."
Push-Location "$PSScriptRoot\TIC.Installer"
$wixVersion = (wix --version).Trim()
$utilVersion = if ($wixVersion -match '^(\d+\.\d+\.\d+)') { $Matches[1] } else { "5.0.2" }
wix extension add -g WixToolset.Util.wixext --version $utilVersion
if ($LASTEXITCODE -ne 0) {
    throw "Failed to install WixToolset.Util.wixext $utilVersion"
}
wix build Package.wxs `
    -ext WixToolset.Util.wixext `
    -bindpath service="$serviceDir" `
    -bindpath tray="$trayDir" `
    -o "$artifacts\TawlahIntegrationConnector.msi"
if ($LASTEXITCODE -ne 0) {
    throw "WiX build failed with exit code $LASTEXITCODE"
}
Pop-Location

$msiPath = Join-Path $artifacts "TawlahIntegrationConnector.msi"
if (-not (Test-Path $msiPath)) {
    throw "MSI not found at $msiPath"
}

Write-Host "MSI: $msiPath"
