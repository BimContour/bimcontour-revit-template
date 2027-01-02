<#
.SYNOPSIS
    Seals each BimContour.Revit plugin module into a single self-contained DLL by ILRepack-merging
    its private dependencies. Runs on the published host payload (Release) as a separate CI step.

.DESCRIPTION
    The host add-in (BimContour.Revit.Host) scans its folder for BimContour.Revit.*.dll modules. Each module
    is published as a plain library with loose third-party dependencies (Microsoft.Extensions.*,
    Nice3point.Revit.*, ...). When several add-ins load different
    versions of those same dependencies into one Revit process, they conflict and crash Revit,
    so this script merges the module-private dependencies into the module DLL.

    Kept loose (shared platform, single pinned version):
      BimContour.Revit.Host, BimContour.Revit.Abstractions, BimContour.Revit.Platform,
      BimContour.Revit.HotReload.Core, BimContour.Revit.Operations.Core,
      BimContour.Revit.Ui, BimContour.Revit.Ui.Core,
      Wpf.Ui, Wpf.Ui.Abstractions, Nice3point.Revit.Toolkit, Nice3point.Revit.Extensions,
      CommunityToolkit.Mvvm, Markdig,
      and all System.* / Microsoft.Bcl.* runtime facades.

    Afterwards the script verifies that the kept-loose platform is self-contained: every
    non-framework assembly referenced by a loose DLL must still be a loose file. A dependency
    this step merged into a module and deleted is a FileNotFoundException in Revit at startup,
    which no compiler or ILRepack warning reports.

.EXAMPLE
    ./seal-modules.ps1 -PublishDir "src/BimContour.Revit.Host/bin/Release.R24/publish/BimContour.Revit.Host" -RevitVersion "2024"
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PublishDir,

    [Parameter(Mandatory = $true)]
    [string]$RevitVersion,

    [Parameter()]
    [string]$ILRepack
)

$ErrorActionPreference = 'Stop'

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

# --- Resolve ILRepack.exe ----------------------------------------------------
if (-not $ILRepack) {
    $ILRepack = Get-ChildItem -Path (Join-Path $HOME '.nuget\packages\ilrepack') -Directory -ErrorAction SilentlyContinue |
        ForEach-Object { Get-ChildItem -Path (Join-Path $_.FullName 'tools\ILRepack.exe') -File -ErrorAction SilentlyContinue } |
        Sort-Object FullName -Descending |
        Select-Object -First 1 -ExpandProperty FullName
}
Assert ($ILRepack -and (Test-Path $ILRepack)) "ILRepack.exe not found. Restore it (add a PackageReference to 'ILRepack') or pass -ILRepack."
$ILRepack = (Resolve-Path $ILRepack).Path

$PublishDir = (Resolve-Path $PublishDir).Path
Assert (Test-Path (Join-Path $PublishDir 'BimContour.Revit.Host.dll')) "Publish payload missing BimContour.Revit.Host.dll: $PublishDir"

# --- Shared platform that must stay loose (per-assembly identity is shared) ---
$keepLooseBaseNames = @(
    'BimContour.Revit.Host',
    'BimContour.Revit.Abstractions',
    'BimContour.Revit.Platform',
    'BimContour.Revit.HotReload.Core',
    'BimContour.Revit.Operations.Core',
    'BimContour.Revit.Ui',
    'BimContour.Revit.Ui.Core',
    'Wpf.Ui',
    # WPF-UI splits its shared WPF-UI.Abstractions runtime dependency out of Wpf.Ui.dll.
    # It must stay loose next to Wpf.Ui, or the host loses its UI types at runtime.
    'Wpf.Ui.Abstractions',
    'Nice3point.Revit.Toolkit',
    # Modules call the Extensions fluent ribbon API (AddPushButton, SetImage, ...), so Extensions is
    # a shared dependency, not a module-private one. Merging it into the modules and deleting the
    # loose file made Revit drop
    # the whole add-in at startup with FileNotFoundException (Version=2024.3.6.0).
    'Nice3point.Revit.Extensions',
    # Shared by loose assemblies (BimContour.Revit.Ui.Core renders the docs site with Markdig,
    # BimContour.Revit.Ui holds the MVVM base). They must stay loose for those references.
    'CommunityToolkit.Mvvm',
    'Markdig'
)

function Test-KeepLoose([string]$BaseName) {
    if ($keepLooseBaseNames -contains $BaseName) { return $true }
    if ($BaseName -like 'System.*' -or $BaseName -like 'Microsoft.Bcl.*') { return $true }
    return $false
}

# --- Discover modules (mirrors BimContour.Revit.Host.Application.ShouldSkip) -------
$modules = Get-ChildItem -Path (Join-Path $PublishDir 'BimContour.Revit.*.dll') -File |
    Where-Object {
        $base = $_.BaseName
        $base -ne 'BimContour.Revit.Host' -and
        $base -ne 'BimContour.Revit.Abstractions' -and
        $base -ne 'BimContour.Revit.Platform' -and
        $base -ne 'BimContour.Revit.HotReload.Core' -and
        $base -ne 'BimContour.Revit.Ui' -and
        -not $base.EndsWith('.Core')
    }

Assert ($modules.Count -gt 0) "No plugin modules found in $PublishDir"

# --- Revit API reference dirs for ILRepack /lib resolution -------------------
$libDirs = New-Object System.Collections.Generic.List[string]
$libDirs.Add($PublishDir)

$nugetRoot = Join-Path $HOME '.nuget\packages'
foreach ($pkg in @('nice3point.revit.api.revitapi', 'nice3point.revit.api.revitapiui')) {
    Get-ChildItem -Path (Join-Path $nugetRoot $pkg) -Directory -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -like "$RevitVersion.*" } |
        ForEach-Object { Get-ChildItem -Path (Join-Path $_.FullName 'ref') -Directory -ErrorAction SilentlyContinue } |
        ForEach-Object { $libDirs.Add($_.FullName) }
}

$libArgs = @()
foreach ($d in $libDirs) { $libArgs += "/lib:$d" }

# --- Seal each module --------------------------------------------------------
foreach ($module in $modules) {
    $moduleName = $module.BaseName
    $moduleDll = $module.FullName
    $coreDll = Join-Path $PublishDir "$moduleName.Core.dll"

    $inputs = New-Object System.Collections.Generic.List[string]
    if (Test-Path $coreDll) { $inputs.Add($coreDll) }

    # Every third-party DLL that is not part of the shared platform gets merged.
    $thirdParty = Get-ChildItem -Path (Join-Path $PublishDir '*.dll') -File |
        Where-Object {
            -not (Test-KeepLoose $_.BaseName) -and
            $_.Name -notlike 'BimContour.Revit.*.dll'
        }
    foreach ($dll in $thirdParty) { $inputs.Add($dll.FullName) }

    if ($inputs.Count -eq 0) {
        Write-Host "Nothing to seal for $moduleName; skipping."
        continue
    }

    $ilArgs = @('/union', '/parallel', '/noRepackRes', "/out:$moduleDll", $moduleDll)
    foreach ($p in $inputs) { $ilArgs += $p }
    foreach ($l in $libArgs) { $ilArgs += $l }

    Write-Host "Sealing $moduleName ($($inputs.Count) assemblies) ..."
    & dotnet $ILRepack @ilArgs
    Assert ($LASTEXITCODE -eq 0) "ILRepack failed for $moduleName (exit $LASTEXITCODE)."
}

# --- Remove the now-merged loose dependencies ---------------------------------
# Keep only: host, the sealed modules, and the shared platform. Every other DLL/PDB
# (Microsoft.Extensions.*, Nice3point.Revit.Logging, JetBrains.Annotations, *.Core)
# is merged into its module and no longer needed loose.
$keepBaseNames = @($keepLooseBaseNames) + @($modules | ForEach-Object { $_.BaseName })

foreach ($file in Get-ChildItem -Path (Join-Path $PublishDir '*') -File) {
    if (-not (Test-KeepLoose $file.BaseName) -and ($keepBaseNames -notcontains $file.BaseName)) {
        Remove-Item -LiteralPath $file.FullName -Force
        Write-Host "Removed $($file.Name)"
    }
}

# --- Verify the kept-loose platform is self-contained -------------------------
# Revit loads each kept-loose DLL from this folder and resolves its references from there too, so
# a dependency that was merged into a module and deleted is a FileNotFoundException at startup —
# exactly how the host lost the whole add-in when Nice3point.Revit.Extensions disappeared while
# BimContour.Revit.Host.dll still referenced it. No compiler or ILRepack warning reports that;
# fail the seal so a broken payload never reaches the installer.
function Test-ExternalAssembly([string]$Name) {
    # .NET Framework, Revit's own assemblies (RevitAPI/AdWindows/UIFramework*) and the WPF stack
    # are provided by the Revit process, never by this payload.
    return $Name -match '^(System|mscorlib|netstandard|WindowsBase|PresentationFramework|PresentationCore|ReachFramework|WindowsFormsIntegration|Accessibility|UIAutomation|Microsoft\.Win32|Microsoft\.CSharp|Microsoft\.VisualBasic|AdWindows|UIFramework|RevitAPI|Autodesk\.Revit)'
}

function Get-ReferencedAssemblyNames([string]$Path) {
    # Assembly.Load(bytes) reads the manifest only: no code runs, dependencies are not resolved, and
    # it behaves the same in Windows PowerShell 5.1 (local `make seal`) and PowerShell 7 (CI).
    $assembly = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($Path))
    return @($assembly.GetReferencedAssemblies() | ForEach-Object { $_.Name })
}

$looseFiles = Get-ChildItem -Path (Join-Path $PublishDir '*.dll') -File
$looseBaseNames = @($looseFiles | ForEach-Object { $_.BaseName })
$missingReferences = New-Object System.Collections.Generic.List[string]

foreach ($file in $looseFiles) {
    foreach ($reference in (Get-ReferencedAssemblyNames $file.FullName)) {
        if (Test-ExternalAssembly $reference) { continue }
        if ($looseBaseNames -notcontains $reference) {
            $missingReferences.Add("$($file.Name) -> $reference")
        }
    }
}

Assert ($missingReferences.Count -eq 0) (
    'Payload is not self-contained; a loose assembly misses a dependency. ' +
    'Add it to $keepLooseBaseNames so it stays loose instead of being merged into a module:' +
    [Environment]::NewLine + '  ' + ($missingReferences -join ([Environment]::NewLine + '  ')))

Write-Host "Done. Payload now:"
Get-ChildItem -Path (Join-Path $PublishDir '*') -File | Select-Object -ExpandProperty Name | Sort-Object | ForEach-Object { Write-Host "  $_" }
