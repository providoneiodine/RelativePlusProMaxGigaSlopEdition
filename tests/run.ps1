# Builds and runs the test suite.
#
# Two things are covered, both chosen because they are otherwise only checkable
# with the sim running:
#
#   BoxAlignment   - one click to an aligned box, against rendered scenes and real
#                    screenshots in tests/fixtures, so it runs without the sim.
#   ConfigRoundTrip - every setting has to survive save -> load unchanged, which is
#                    otherwise only noticed when a value silently resets.
#   NameOverlap    - which rows' names run on under the lap time and get a backing.
#   LayoutMetrics  - the derived column and row geometry, which otherwise only shows
#                    up as columns landing wrong over a running sim.
#   GripCoefficient - the grip model's shape. There is no ground truth to check it
#                    against, so these pin the properties it must have to be worth
#                    showing: flat across the normal window, monotonic, wetness-capped.
#   PitTracking    - pit laps, stop durations and out-lap windows, all derived from a
#                    stream of per-tick booleans and none of them checkable live.
#   FuelAndOrder   - fuel burn from clean laps and the live class order, both fed
#                    tick by tick and neither checkable against a known truth live.
#   LapFormatting  - the text that reaches the screen, plus the timed-race lap estimate.
#                    A lap time rendered wrongly does not look wrong on a moving overlay.
#   IRatingPrediction - a reconstruction of an unpublished formula, so these pin the
#                    properties it must have rather than exact numbers.
#   SessionParsing - the hand-rolled YAML scan, where a mis-scan shows up as the wrong
#                    name against the wrong car rather than as an error.
#   PitPrediction  - pit exit maths: learned lane loss, stop estimate, rejoin position
#                    and the recorded track outline, none checkable without a real stop.
#   StripEvents    - the event strip's timing rules: what fires, how long it shows,
#                    and what never flickers. Impossible to judge on a moving overlay.
#   TyreLife       - the tyre degradation model, pinned the same way as the grip model:
#                    on the properties it must have, there being no ground truth.
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$src  = Join-Path $root 'src'
$out  = Join-Path $env:TEMP 'RelativePlus.tests'

if (-not (Test-Path $out)) { New-Item -ItemType Directory -Path $out | Out-Null }
. (Join-Path $PSScriptRoot 'Suite.ps1')

$failed = 0

function Invoke-Suite($name, $sources, [switch]$Wpf) {
    $exe = Build-Suite $name $sources $out -Wpf:$Wpf

    Write-Host ""
    Write-Host "== $name =="
    & $exe
    if ($LASTEXITCODE -ne 0) { $script:failed++ }
}

# Real screenshots of the box, read by the BoxAlignment suite.
$fixtures = Join-Path $PSScriptRoot 'fixtures'
# Local-only screenshots; without them the real-capture section is skipped.
if (Test-Path $fixtures) { $env:RP_FIXTURES = $fixtures } else { Remove-Item Env:RP_FIXTURES -ErrorAction SilentlyContinue }

Invoke-Suite 'BoxAlignment' @(
    (Join-Path $src 'Screen\Frame.cs'),
    (Join-Path $src 'Screen\PanelFinder.cs'),
    (Join-Path $src 'Screen\RowGrid.cs'),
    (Join-Path $src 'Screen\TitleTemplate.cs'),
    (Join-Path $src 'Screen\BoxAligner.cs'),
    (Join-Path $src 'Screen\BoxRelocator.cs'),
    (Join-Path $src 'Screen\ScreenCapture.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'BoxAlignment.cs')
)

# Which rows' names run under the lap time, on synthetic strips and a real screenshot.
$env:RP_CFG = Join-Path $root 'bin\RelativePlus.cfg'
Invoke-Suite 'NameOverlap' @(
    (Join-Path $src 'Screen\Frame.cs'),
    (Join-Path $src 'Screen\PanelFinder.cs'),
    (Join-Path $src 'Screen\RowGrid.cs'),
    (Join-Path $src 'Screen\TitleTemplate.cs'),
    (Join-Path $src 'Screen\BoxAligner.cs'),
    (Join-Path $src 'Screen\ScreenCapture.cs'),
    (Join-Path $src 'Screen\NameCollision.cs'),
    (Join-Path $src 'Configuration\OverlayConfig.cs'),
    (Join-Path $src 'Ui\Layout\OverlayMetrics.cs'),
    (Join-Path $src 'Ui\Layout\LayoutCalculator.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'NameOverlap.cs')
)

Invoke-Suite 'LayoutMetrics' @(
    (Join-Path $src 'Configuration\OverlayConfig.cs'),
    (Join-Path $src 'Ui\Layout\OverlayMetrics.cs'),
    (Join-Path $src 'Ui\Layout\LayoutCalculator.cs'),
    (Join-Path $PSScriptRoot 'LayoutMetrics.cs')
)

Invoke-Suite 'PitTracking' @(
    (Join-Path $src 'Telemetry\RelativeModel.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'PitTracking.cs')
)

Invoke-Suite 'FuelAndOrder' @(
    (Join-Path $src 'Telemetry\FuelModel.cs'),
    (Join-Path $src 'Telemetry\LiveOrder.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'FuelAndOrder.cs')
)

Invoke-Suite 'LapFormatting' @(
    (Join-Path $src 'Telemetry\RelativeModel.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'LapFormatting.cs')
)

Invoke-Suite 'IRatingPrediction' @(
    (Join-Path $src 'Telemetry\IRatingPredictor.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'IRatingPrediction.cs')
)

Invoke-Suite 'StripEvents' @(
    (Join-Path $src 'Telemetry\Conditions.cs'),
    (Join-Path $src 'Telemetry\GripModel.cs'),
    (Join-Path $src 'Telemetry\EstCurve.cs'),
    (Join-Path $src 'Telemetry\RejoinPredictor.cs'),
    (Join-Path $src 'Telemetry\SessionInfo.cs'),
    (Join-Path $src 'Ui\Events\StripEvents.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'StripEvents.cs')
)

Invoke-Suite 'SessionParsing' @(
    (Join-Path $src 'Telemetry\SessionInfo.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'SessionParsing.cs')
)

Invoke-Suite 'TyreLife' @(
    (Join-Path $src 'Telemetry\TyreModel.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'TyreLife.cs')
)

Invoke-Suite 'GripCoefficient' @(
    (Join-Path $src 'Telemetry\GripModel.cs'),
    (Join-Path $PSScriptRoot 'GripCoefficient.cs')
)

Invoke-Suite 'ConfigRoundTrip' @(
    (Join-Path $src 'Configuration\OverlayConfig.cs'),
    (Join-Path $PSScriptRoot 'ConfigRoundTrip.cs')
)

Invoke-Suite 'PitPrediction' @(
    (Join-Path $src 'Telemetry\EstCurve.cs'),
    (Join-Path $src 'Telemetry\PitLossModel.cs'),
    (Join-Path $src 'Telemetry\PitServiceModel.cs'),
    (Join-Path $src 'Telemetry\RejoinPredictor.cs'),
    (Join-Path $src 'Telemetry\TrackOutline.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'PitPrediction.cs')
)

# Real font against the shipped config's column widths.
$env:RP_FONTS = Join-Path $root 'assets\fonts'
$env:RP_CFG = Join-Path $root 'bin\RelativePlus.cfg'
Invoke-Suite 'FontFit' @(
    (Join-Path $src 'Configuration\OverlayConfig.cs'),
    (Join-Path $src 'Ui\Layout\OverlayMetrics.cs'),
    (Join-Path $src 'Ui\Layout\LayoutCalculator.cs'),
    (Join-Path $PSScriptRoot 'Harness.cs'),
    (Join-Path $PSScriptRoot 'FontFit.cs')
) -Wpf

Write-Host ""
if ($failed -gt 0) {
    Write-Host "$failed SUITE(S) FAILED"
    exit 1
}
Write-Host "ALL SUITES PASSED"
exit 0
