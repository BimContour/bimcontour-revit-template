<#
.SYNOPSIS
    Builds a clean external module from the local BimContour NuGet feed for every selected Revit year.
.DESCRIPTION
    The consumer project uses only the BimContour.Revit.Sdk package: no repository ProjectReference,
    no Directory.Build.props and no source copy. The SDK selects RevitYear, package versions,
    Revit/Nice3point references, analyzers and build checks. The script also packs the consumer and
    verifies the template package can be installed in an isolated dotnet-new home.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$FeedDirectory,
    [string]$Version = '1.0.0',
    [int[]]$RevitYears = @(22, 23, 24, 25, 26, 27)
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$feed = (Resolve-Path $FeedDirectory).Path
$repositoryRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$bim = Join-Path $repositoryRoot 'bim.ps1'
$work = Join-Path ([IO.Path]::GetTempPath()) ('bimcontour-consumer-' + [guid]::NewGuid().ToString('N'))
$previousCliHome = $env:DOTNET_CLI_HOME
New-Item -ItemType Directory -Path $work | Out-Null

function Invoke-DotNet([string[]]$Arguments, [string]$WorkingDirectory = $work) {
    Push-Location $WorkingDirectory
    try {
        & dotnet @Arguments
        if ($LASTEXITCODE -ne 0) { throw "dotnet $($Arguments -join ' ') failed with exit $LASTEXITCODE." }
    }
    finally { Pop-Location }
}

try {
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="bimcontour-local" value="$feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
</configuration>
"@ | Set-Content -LiteralPath (Join-Path $work 'NuGet.config') -Encoding utf8

    $consumer = @'
<Project Sdk="BimContour.Revit.Sdk/1.0.0">
  <PropertyGroup>
    <RevitYear>$(BimContourConsumerYear)</RevitYear>
    <BimContourVersion>1.0.0</BimContourVersion>
    <AssemblyName>External.Consumer</AssemblyName>
    <RootNamespace>External.Consumer</RootNamespace>
    <PackageId>External.Consumer</PackageId>
    <IsPackable>true</IsPackable>
    <Version>1.0.0</Version>
  </PropertyGroup>
</Project>
'@
    $consumer = $consumer.Replace('BimContour.Revit.Sdk/1.0.0', "BimContour.Revit.Sdk/$Version")
    $consumer = $consumer.Replace('<BimContourVersion>1.0.0</BimContourVersion>', "<BimContourVersion>$Version</BimContourVersion>")
    Set-Content -LiteralPath (Join-Path $work 'External.Consumer.csproj') -Value $consumer -Encoding utf8
    @'
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using BimContour.Revit.Abstractions;
using BimContour.Revit.Operations.Core;
using BimContour.Revit.Ui.HotReload;
using BimContour.Revit.Ui.Services;

namespace External.Consumer;

public sealed class ConsumerPlugin : IBimContourPlugin
{
    public string Name => "External.Consumer";
    public void OnStartup(UIControlledApplication application) { }
    public void OnShutdown(UIControlledApplication application) { }
}

[Transaction(TransactionMode.ReadOnly)]
public sealed class ConsumerCommand : HotCommand
{
    public static readonly OperationId Id = OperationId.Parse("external.consumer.read");

    protected override void RunOwn(UIApplication application)
    {
        _ = UiApplicationProvider.Current;
        _ = Id;
    }
}
'@ | Set-Content -LiteralPath (Join-Path $work 'Consumer.cs') -Encoding utf8

    foreach ($revit in $RevitYears) {
        $year = 2000 + $revit
        Write-Host "Building clean external consumer for Revit $year..."
        Invoke-DotNet @('build', 'External.Consumer.csproj', '-c', 'Release', "--property:BimContourConsumerYear=$revit", '-v:q')
        $dll = Get-ChildItem (Join-Path $work 'bin/Release') -Recurse -Filter 'External.Consumer.dll' -File |
            Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
        if (-not $dll) { throw "Consumer assembly missing for Revit $year under $work/bin/Release." }
    }

    Write-Host 'Checking BIMC010 extra-manifest build guard...'
    Set-Content -LiteralPath (Join-Path $work 'Unexpected.addin') -Value '<RevitAddIns />' -Encoding utf8
    $previousPreference = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
    try {
        Push-Location $work
        try { $guardOutput = & dotnet build External.Consumer.csproj -c Release -p:BimContourConsumerYear=24 -v:q 2>&1 | Out-String; $guardExit = $LASTEXITCODE }
        finally { Pop-Location }
    }
    finally {
        $PSNativeCommandUseErrorActionPreference = $previousPreference
        Remove-Item -LiteralPath (Join-Path $work 'Unexpected.addin') -Force
    }
    if ($guardExit -eq 0 -or $guardOutput -notmatch 'BIMC010') {
        throw "Expected an extra .addin manifest to fail with BIMC010, got exit $guardExit.`n$guardOutput"
    }

    Write-Host 'Packing the external consumer module...'
    $packOutput = Join-Path $work 'consumer-pack'
    Push-Location $work
    try {
        $packageText = & pwsh -NoProfile -File $bim package -Project 'External.Consumer.csproj' -Revit 24 -Version 1.0.1 -Output $packOutput -Json 2>&1 | Out-String
        $packageExit = $LASTEXITCODE
    }
    finally { Pop-Location }
    if ($packageExit -ne 0) { throw "bim package failed for the external consumer: $packageText" }
    $packageResult = $packageText | ConvertFrom-Json
    if (!$packageResult.ok -or !(Test-Path -LiteralPath $packageResult.package) -or $packageResult.version -ne '1.0.1') {
        throw "bim package did not produce the expected module package: $packageText"
    }

    $templates = Join-Path $feed "BimContour.Revit.Templates.$Version.nupkg"
    if (Test-Path -LiteralPath $templates) {
        Write-Host 'Installing packed dotnet templates into an isolated CLI home...'
        $env:DOTNET_CLI_HOME = Join-Path $work 'cli'
        Invoke-DotNet @('new', 'install', $templates)
        $list = & dotnet new list bim-revit 2>&1 | Out-String
        if ($LASTEXITCODE -ne 0 -or $list -notmatch 'bim-revit-platform' -or $list -notmatch 'bim-revit-module' -or $list -notmatch 'bim-revit-command') {
            throw "Packed templates were not registered: $list"
        }
        Invoke-DotNet @('new', 'bim-revit-platform', '-n', 'PackedNorthwind', '-o', 'PackedNorthwind')
        if (!(Test-Path -LiteralPath (Join-Path $work 'PackedNorthwind/src/PackedNorthwind.Revit.Host/PackedNorthwind.Revit.Host.csproj'))) {
            throw 'The packed platform template did not generate the renamed host project.'
        }
    }

    Write-Host "External consumer verified for Revit years: $($RevitYears -join ', ')."
}
finally {
    $env:DOTNET_CLI_HOME = $previousCliHome
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
