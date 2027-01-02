<#
.SYNOPSIS
    Builds and packs versioned BimContour SDK, shared library, analyzer and template packages.
.DESCRIPTION
    Produces a local NuGet feed:
      BimContour.Revit.Sdk / Templates / Analyzers  -> <Version>
      BimContour.Revit.<Library>                     -> <Version>-rNN per Revit year
    The -rNN suffix keeps Revit-version-sensitive assemblies with compatible versions. The SDK
    selects the right package version from RevitYear. Source/submodule workflows remain untouched;
    this script only writes to the output directory (default artifacts/packages).
#>
[CmdletBinding()]
param(
    [string]$Version = '1.0.0',
    [int[]]$RevitYears = @(22, 23, 24, 25, 26, 27),
    [string]$OutputDirectory,
    [switch]$SkipTemplates
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
if (-not $root) { $root = Split-Path -Parent $PSScriptRoot }
$root = (Resolve-Path $root).Path
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts/packages' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

function Invoke-DotNet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments -join ' ') failed with exit $LASTEXITCODE." }
}

function Get-ProjectDirectory([string]$RelativeProject) {
    return Join-Path $root (Split-Path $RelativeProject -Parent)
}

function Find-BuiltAssembly([string]$ProjectRelative, [string]$Revit, [string]$AssemblyName) {
    $projectDir = Get-ProjectDirectory $ProjectRelative
    $bin = Join-Path $projectDir 'bin'
    $matches = Get-ChildItem $bin -Recurse -Filter "$AssemblyName.dll" -File -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match "Release\.R$Revit|\\Release\\|\\netstandard2\.0\\|\\net(8|10)\.0-windows" } |
        Sort-Object LastWriteTimeUtc -Descending
    if (-not $matches) { throw "Built assembly $AssemblyName.dll was not found under $bin for R$Revit." }
    return $matches[0].FullName
}

function Pack-Library(
    [string]$Id,
    [string]$PackageVersion,
    [string]$DllPath,
    [string]$LibPath,
    [string]$Description) {
    Invoke-DotNet @(
        'pack', (Join-Path $root 'sdk/BimContour.Revit.Package/BimContour.Revit.Package.csproj'),
        '-c', 'Release', '--no-restore', '-v:q',
        "-p:BimContourPackageId=$Id",
        "-p:BimContourPackageVersion=$PackageVersion",
        "-p:BimContourPackageFiles=$DllPath",
        "-p:BimContourPackageLibPath=$LibPath",
        "-p:BimContourPackageDescription=$Description",
        "-p:BimContourPackageOutput=$OutputDirectory"
    )
}

# Analyzers first: the SDK package embeds the built analyzer assembly.
Invoke-DotNet @('pack', (Join-Path $root 'src/BimContour.Revit.Analyzers/BimContour.Revit.Analyzers.csproj'),
    '-c', 'Release', '-o', $OutputDirectory, "-p:Version=$Version", '-v:q')
Invoke-DotNet @('pack', (Join-Path $root 'sdk/BimContour.Revit.Sdk/BimContour.Revit.Sdk.csproj'),
    '-c', 'Release', '-o', $OutputDirectory, "-p:Version=$Version", '-v:q')

# Restore the metadata pack project once; subsequent packs only change metadata/files.
Invoke-DotNet @('restore', (Join-Path $root 'sdk/BimContour.Revit.Package/BimContour.Revit.Package.csproj'), '-v:q')

foreach ($revit in $RevitYears) {
    $year = 2000 + $revit
    $packageVersion = "$Version-r$revit"
    $tfm = if ($year -le 2024) { 'net48' } elseif ($year -le 2026) { 'net8.0-windows7.0' } else { 'net10.0-windows7.0' }

    Write-Host "Building shared libraries for Revit $year ($packageVersion)..."
    Invoke-DotNet @('build', (Join-Path $root 'src/BimContour.Revit.Ui/BimContour.Revit.Ui.csproj'),
        '-c', "Release.R$revit", '--nologo', '-v:q', "-p:Version=$Version", '-p:PublishAddin=false', '-p:LaunchRevit=false')
    Invoke-DotNet @('build', (Join-Path $root 'src/BimContour.Revit.Testing/BimContour.Revit.Testing.csproj'),
        '-c', "Release.R$revit", '--nologo', '-v:q', "-p:Version=$Version", '-p:PublishAddin=false', '-p:LaunchRevit=false')

    $packages = @(
        @{ Id = 'BimContour.Revit.Abstractions'; Project = 'src/BimContour.Revit.Abstractions/BimContour.Revit.Abstractions.csproj'; Assembly = 'BimContour.Revit.Abstractions'; Lib = "lib/$tfm"; Description = 'Stable plugin/skill contracts for BimContour Revit modules.' },
        @{ Id = 'BimContour.Revit.HotReload.Core'; Project = 'src/BimContour.Revit.HotReload.Core/BimContour.Revit.HotReload.Core.csproj'; Assembly = 'BimContour.Revit.HotReload.Core'; Lib = 'lib/netstandard2.0'; Description = 'Revit-free hot-reload path contract for BimContour.' },
        @{ Id = 'BimContour.Revit.Operations.Core'; Project = 'src/BimContour.Revit.Operations.Core/BimContour.Revit.Operations.Core.csproj'; Assembly = 'BimContour.Revit.Operations.Core'; Lib = 'lib/netstandard2.0'; Description = 'Typed operation registry and dispatcher policy for BimContour.' },
        @{ Id = 'BimContour.Revit.Ui.Core'; Project = 'src/BimContour.Revit.Ui.Core/BimContour.Revit.Ui.Core.csproj'; Assembly = 'BimContour.Revit.Ui.Core'; Lib = 'lib/netstandard2.0'; Description = 'Revit-free UI helpers and progress cancellation for BimContour.' },
        @{ Id = 'BimContour.Revit.Platform'; Project = 'src/BimContour.Revit.Platform/BimContour.Revit.Platform.csproj'; Assembly = 'BimContour.Revit.Platform'; Lib = "lib/$tfm"; Description = 'Stable Revit platform and operations adapter for BimContour.' },
        @{ Id = 'BimContour.Revit.Ui'; Project = 'src/BimContour.Revit.Ui/BimContour.Revit.Ui.csproj'; Assembly = 'BimContour.Revit.Ui'; Lib = "lib/$tfm"; Description = 'Shared WPF UI and operation review components for BimContour.' },
        @{ Id = 'BimContour.Revit.Testing'; Project = 'src/BimContour.Revit.Testing/BimContour.Revit.Testing.csproj'; Assembly = 'BimContour.Revit.Testing'; Lib = "lib/$tfm"; Description = 'Temporary document and model assertion fixtures for BimContour tests.' }
    )
    foreach ($package in $packages) {
        $dll = Find-BuiltAssembly $package.Project $revit $package.Assembly
        Pack-Library $package.Id $packageVersion $dll $package.Lib $package.Description
    }
}

if (-not $SkipTemplates) {
    $templateProject = Join-Path $root 'sdk/BimContour.Revit.Templates/BimContour.Revit.Templates.csproj'
    if (Test-Path $templateProject) {
        Invoke-DotNet @('pack', $templateProject, '-c', 'Release', '-o', $OutputDirectory, "-p:Version=$Version", '-v:q')
    }
}

Write-Host "Packed BimContour $Version for Revit years: $($RevitYears -join ', ')."
Get-ChildItem $OutputDirectory -Filter '*.nupkg' | Sort-Object Name | ForEach-Object { Write-Host "  $($_.Name)" }
