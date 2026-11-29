# Builds and runs PitProbe against a running iRacing session. Not part of run.ps1, since it
# needs the sim. Copies the learned pit lane and track data so the probe predicts as the app does.
param([int]$Seconds = 40)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out  = Join-Path $env:TEMP 'RelativePlus.tests'
if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
. (Join-Path $PSScriptRoot 'Suite.ps1')
$sources = @(Get-ChildItem (Join-Path $root 'src\Telemetry\*.cs') | ForEach-Object { $_.FullName }) +
           (Join-Path $root 'src\Ui\Events\StripEvents.cs') + (Join-Path $PSScriptRoot 'PitProbe.cs')
$exe = Build-Suite 'PitProbe' $sources $out
$binDir = Split-Path -Parent $exe
foreach ($f in @('pitlane.dat', 'tracks')) {
    $src = Join-Path $root "bin\$f"
    if (Test-Path $src) { Copy-Item $src $binDir -Recurse -Force }
}
& $exe $Seconds
exit $LASTEXITCODE
