<#
.SYNOPSIS
    Runs the Revit-hosted operation/model fixture tests on a licensed Windows runner.
.DESCRIPTION
    The live tests launch Revit through Nice3point.TUnit.Revit and create throwaway project
    documents; they never save a model. If the requested Revit executable is absent the script
    reports the live layer as SKIPPED (exit 0 with -AllowSkip, otherwise exit 2) so CI logs keep
    Core/build results separate from live evidence. Ribbon, WPF, hot reload and host UI checks
    still follow docs/V0.4-LIVE-CHECKLIST.md because they require an interactive desktop session.
#>
[CmdletBinding()]
param(
    [ValidateSet(22, 23, 24, 25, 26, 27)]
    [int]$Revit = 24,
    [switch]$AllowSkip
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$year = 2000 + $Revit
$candidates = @(@(
    "C:\Program Files\Autodesk\Revit $year\Revit.exe",
    "C:\Program Files\Autodesk\Revit $year\Revit$year.exe"
) | Where-Object { Test-Path -LiteralPath $_ })

if ($candidates.Count -eq 0) {
    $message = "SKIPPED live Revit $year checks: Revit $year is not installed on this runner. Core/build results are reported separately."
    Write-Host $message
    if ($AllowSkip) { exit 0 }
    exit 2
}

Write-Host "LIVE layer: Revit $year at $($candidates[0])"
$testProject = Join-Path $root "tests/BimContour.Revit.Sample.Tests/BimContour.Revit.Sample.Tests.csproj"
& dotnet test $testProject -c "Debug.R$Revit"
if ($LASTEXITCODE -ne 0) {
    Write-Host "LIVE tests failed for Revit $year (exit $LASTEXITCODE)."
    exit $LASTEXITCODE
}

Write-Host "LIVE template tests passed for Revit $year. Host, ribbon, WPF and hot-reload UI evidence is recorded separately in docs/V1.0.0-FIRST-RUN-VERIFICATION.md."
