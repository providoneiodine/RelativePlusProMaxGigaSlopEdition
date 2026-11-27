# Builds and runs LiveProbe against a running iRacing session. Not part of run.ps1,
# since it needs the sim; writes session.yaml next to the probe for inspection.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$out  = Join-Path $env:TEMP 'RelativePlus.tests'
if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
. (Join-Path $PSScriptRoot 'Suite.ps1')
$sources = @(Get-ChildItem (Join-Path $root 'src\Telemetry\*.cs') | ForEach-Object { $_.FullName }) + (Join-Path $PSScriptRoot 'LiveProbe.cs')
$exe = Build-Suite 'LiveProbe' $sources $out
Push-Location $out
try { & $exe; exit $LASTEXITCODE } finally { Pop-Location }
