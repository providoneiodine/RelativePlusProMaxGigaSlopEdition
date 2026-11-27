# Builds RelativePlus for .NET 8 into bin\ as a single framework-dependent exe.
# Needs the .NET 8 SDK to build, and the .NET 8 Desktop Runtime to run.
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out  = Join-Path $root 'bin'
$proj = Join-Path $root 'RelativePlus.csproj'
$icon = Join-Path $root 'assets\RelativePlus.ico'
$carSprite = Join-Path $root 'assets\car_manufacturer.png'

if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }

# Single-file keeps bin\ as it was: one exe beside the user's config and title files.
& dotnet publish $proj -c Release -o $out --nologo -v quiet -p:PublishSingleFile=true
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }

# Ship the icon next to the exe: the tray reads it from disk, which keeps it
# swappable without a rebuild.
if (Test-Path $icon) { Copy-Item $icon (Join-Path $out 'RelativePlus.ico') -Force }

# Manufacturer icon sprite sheet, read from disk the same way for the same reason.
if (Test-Path $carSprite) { Copy-Item $carSprite (Join-Path $out 'car_manufacturer.png') -Force }

# The embedded font's licence has to travel with the exe.
Copy-Item (Join-Path $root 'assets\fonts\OFL.txt') (Join-Path $out 'Allo-OFL.txt') -Force

Write-Host "Build OK -> $(Join-Path $out 'RelativePlus.exe')"
