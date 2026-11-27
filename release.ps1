# Builds RelativePlus and packages it for release.
#
# Produces dist\RelativePlus-<version>.zip containing just what someone needs to
# run it: the exe, its icon, the README, and a starter config. Deliberately no
# relative.title - it is captured on each machine when the box is first aligned.
param(
    [string]$Version = "1.0.0"
)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$bin  = Join-Path $root 'bin'
$dist = Join-Path $root 'dist'
$stage = Join-Path $dist "RelativePlus-$Version"

Write-Host "Building..."
& (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { throw "Build failed" }

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage -Force | Out-Null

Copy-Item (Join-Path $bin 'RelativePlus.exe') $stage
Copy-Item (Join-Path $bin 'RelativePlus.ico') $stage
Copy-Item (Join-Path $root 'README.md') $stage
Copy-Item (Join-Path $bin 'Allo-OFL.txt') $stage

# A config with geometry stripped: the tuned proportions are worth shipping, but
# a window position from someone else's monitor layout is not.
$cfgSrc = Join-Path $bin 'RelativePlus.cfg'
if (Test-Path $cfgSrc) {
    # ASCII, not utf8: PowerShell's utf8 writes a BOM, which lands on the first
    # line of the file. The parser splits on lines and would carry it into that
    # key - harmless only for as long as line one stays a comment.
    Get-Content $cfgSrc |
        Where-Object { $_ -notmatch '^(left|top|width|height)=' } |
        Set-Content (Join-Path $stage 'RelativePlus.cfg') -Encoding ascii
}

$zip = Join-Path $dist "RelativePlus-$Version.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }

Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip)

$size = [math]::Round((Get-Item $zip).Length / 1KB, 1)
Write-Host ""
Write-Host "Release OK -> $zip  ($size KB)"
Get-ChildItem $stage | ForEach-Object { Write-Host ("  " + $_.Name) }
