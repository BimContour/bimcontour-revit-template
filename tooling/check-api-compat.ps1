param(
    [string]$Baseline = (Join-Path $PSScriptRoot '..\api\public-api-1.0.txt'),
    [switch]$Update
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$baseline = [IO.Path]::GetFullPath($Baseline)
$project = Join-Path $PSScriptRoot 'api-compat/ApiCompat.csproj'
$surface = @(
    (Join-Path $root 'src/BimContour.Revit.Abstractions'),
    (Join-Path $root 'src/BimContour.Revit.HotReload.Core'),
    (Join-Path $root 'src/BimContour.Revit.Operations.Core'),
    (Join-Path $root 'src/BimContour.Revit.Ui.Core'),
    (Join-Path $root 'src/BimContour.Revit.Platform'),
    (Join-Path $root 'src/BimContour.Revit.Ui')
)
$mode = if ($Update) { '--write' } else { '--check' }
& dotnet run --project $project -c Release -- $mode $baseline @surface
exit $LASTEXITCODE
