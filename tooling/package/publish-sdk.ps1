<#
.SYNOPSIS
    Validates and publishes a complete BimContour v1.0 package set to a NuGet v3 feed.
.DESCRIPTION
    The API key is read only from NUGET_API_KEY (or the named environment variable). It is never
    printed, written to the receipt or accepted as a plain script parameter. -WhatIf validates all
    packages and prints the planned push list without needing a key or contacting the registry.
    Existing identical packages are skipped with --skip-duplicate, making retries safe.
#>
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$PackagesDirectory = (Join-Path $PSScriptRoot '..\..\artifacts\packages'),
    [string]$Version = '1.0.0',
    [int[]]$RevitYears = @(22, 23, 24, 25, 26, 27),
    [string]$Source = 'https://api.nuget.org/v3/index.json',
    [string]$ApiKeyEnvironmentVariable = 'NUGET_API_KEY',
    [string]$Username,
    [switch]$SourceCredentials,
    [string]$ReceiptLabel = 'nuget-org'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($Version -notmatch '^\d+\.\d+\.\d+([.-][0-9A-Za-z.-]+)?$') { throw "Invalid package version '$Version'." }
if (!$Source.StartsWith('https://', [StringComparison]::OrdinalIgnoreCase)) { throw 'The NuGet source must use HTTPS.' }
$directory = (Resolve-Path -LiteralPath $PackagesDirectory).Path
Add-Type -AssemblyName System.IO.Compression.FileSystem

$sharedIds = @(
    'BimContour.Revit.Abstractions',
    'BimContour.Revit.HotReload.Core',
    'BimContour.Revit.Operations.Core',
    'BimContour.Revit.Ui.Core',
    'BimContour.Revit.Platform',
    'BimContour.Revit.Ui',
    'BimContour.Revit.Testing'
)
$expected = [Collections.Generic.List[object]]::new()
foreach ($revit in $RevitYears) {
    foreach ($id in $sharedIds) {
        $expected.Add([pscustomobject]@{ Id = $id; PackageVersion = "$Version-r$revit"; Kind = 'shared-library' })
    }
}
foreach ($id in 'BimContour.Revit.Analyzers','BimContour.Revit.Templates','BimContour.Revit.Sdk') {
    $expected.Add([pscustomobject]@{ Id = $id; PackageVersion = $Version; Kind = 'tool' })
}

$validated = [Collections.Generic.List[object]]::new()
foreach ($package in $expected) {
    $file = Join-Path $directory "$($package.Id).$($package.PackageVersion).nupkg"
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing expected package: $file. Run tooling/package/pack-sdk.ps1 -Version $Version first." }
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $nuspecEntry = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
        if (!$nuspecEntry) { throw "Package has no nuspec: $file" }
        $reader = [IO.StreamReader]::new($nuspecEntry.Open())
        try { [xml]$nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $metadata = $nuspec.package.metadata
        if ([string]$metadata.id -ne $package.Id -or [string]$metadata.version -ne $package.PackageVersion) {
            throw "Package identity mismatch for $file (found $($metadata.id) $($metadata.version))."
        }
        $licenseNode = $metadata.ChildNodes | Where-Object { $_.LocalName -eq 'license' } | Select-Object -First 1
        if (!$licenseNode -or $licenseNode.GetAttribute('type') -ne 'expression' -or $licenseNode.InnerText -ne 'MIT') { throw "Package is missing MIT license metadata: $file" }
        $readmeNode = $metadata.ChildNodes | Where-Object { $_.LocalName -eq 'readme' } | Select-Object -First 1
        if (!$readmeNode -or $readmeNode.InnerText -ne 'README.md' -or -not ($zip.Entries | Where-Object { $_.FullName -ieq 'README.md' })) { throw "Package is missing README.md metadata/content: $file" }
        if ($package.Kind -eq 'shared-library') {
            if (-not ($zip.Entries | Where-Object { $_.FullName -like "lib/*/$($package.Id).dll" })) { throw "Shared-library DLL missing from $file" }
        } elseif ($package.Id -eq 'BimContour.Revit.Sdk') {
            foreach ($required in 'Sdk/Sdk.props','Sdk/Sdk.targets','analyzers/dotnet/cs/BimContour.Revit.Analyzers.dll') {
                if (-not ($zip.Entries | Where-Object { $_.FullName -ieq $required })) { throw "SDK payload missing '$required' from $file" }
            }
        } elseif ($package.Id -eq 'BimContour.Revit.Analyzers') {
            if (-not ($zip.Entries | Where-Object { $_.FullName -like 'analyzers/dotnet/cs/*.dll' })) { throw "Analyzer DLL missing from $file" }
        } elseif ($package.Id -eq 'BimContour.Revit.Templates') {
            foreach ($required in 'content/.template.config/template.json','content/module/.template.config/template.json','content/command/.template.config/template.json') {
                if (-not ($zip.Entries | Where-Object { $_.FullName -ieq $required })) { throw "Template payload missing '$required' from $file" }
            }
        }
    }
    finally { $zip.Dispose() }
    $validated.Add([pscustomobject]@{
        Id = $package.Id
        Version = $package.PackageVersion
        Kind = $package.Kind
        File = $file
        Sha256 = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
        Bytes = (Get-Item -LiteralPath $file).Length
    })
}

Write-Host "Validated $($validated.Count) packages for version ${Version}: SDK/analyzer/template metadata and payloads, shared-library DLLs, README and MIT license."
if ($WhatIfPreference) {
    foreach ($package in $validated) {
        Write-Host "[WhatIf] would push $($package.Id) $($package.Version) ($($package.Bytes) bytes, sha256 $($package.Sha256)) to $Source"
    }
    Write-Host "Dry run complete: $($validated.Count) packages would be pushed. No registry contact or credential required."
    return
}

$apiKey = [Environment]::GetEnvironmentVariable($ApiKeyEnvironmentVariable)
if ([string]::IsNullOrWhiteSpace($apiKey)) {
    throw "NuGet API key is not configured. Trusted Publishing (NuGet/login@v1) supplies a short-lived key to the workflow; local pushes use a scoped key in the environment variable $ApiKeyEnvironmentVariable. Never pass a key as a command-line parameter."
}

$receipt = [Collections.Generic.List[object]]::new()
$started = [DateTimeOffset]::UtcNow
$temporaryConfig = $null
if ($SourceCredentials) {
    if ([string]::IsNullOrWhiteSpace($Username)) { throw '-Username is required with -SourceCredentials.' }
    $safeUser = [Security.SecurityElement]::Escape($Username)
    $safeToken = [Security.SecurityElement]::Escape($apiKey)
    $temporaryConfig = Join-Path ([IO.Path]::GetTempPath()) ('bimcontour-nuget-' + [guid]::NewGuid().ToString('N') + '.config')
    @"
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="bimcontour-publish" value="$([Security.SecurityElement]::Escape($Source))" />
  </packageSources>
  <packageSourceCredentials>
    <bimcontour-publish>
      <add key="Username" value="$safeUser" />
      <add key="ClearTextPassword" value="$safeToken" />
    </bimcontour-publish>
  </packageSourceCredentials>
</configuration>
"@ | Set-Content -LiteralPath $temporaryConfig -Encoding utf8
}
try {
foreach ($package in $validated) {
    if (!$PSCmdlet.ShouldProcess("$($package.Id) $($package.Version) -> $Source", 'Push NuGet package')) { continue }
    Write-Host "Pushing $($package.Id) $($package.Version)..."
    $previousPreference = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
    try {
        $pushArguments = @('nuget', 'push', $package.File, '--source', $Source, '--api-key', $apiKey, '--skip-duplicate', '--no-symbols')
        if ($temporaryConfig) { $pushArguments += @('--configfile', $temporaryConfig) }
        $output = & dotnet @pushArguments 2>&1 | Out-String
        $exit = $LASTEXITCODE
    }
    finally { $PSNativeCommandUseErrorActionPreference = $previousPreference }
    if ($exit -ne 0) {
        # dotnet does not echo the key, but redact defensively before including output in errors.
        $safeOutput = $output.Replace($apiKey, '***')
        throw "Push failed for $($package.Id) $($package.Version) (exit $exit):`n$safeOutput"
    }
    $receipt.Add([pscustomobject]@{
        id = $package.Id
        version = $package.Version
        sha256 = $package.Sha256
        bytes = $package.Bytes
        source = $Source
        pushedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
        result = $output.Trim()
    })
}
}
finally {
    if ($temporaryConfig -and (Test-Path -LiteralPath $temporaryConfig)) { Remove-Item -LiteralPath $temporaryConfig -Force }
}
$receiptPath = Join-Path $directory "publish-receipt-$Version-$ReceiptLabel.json"
[pscustomobject]@{
    version = $Version
    source = $Source
    startedAtUtc = $started.ToString('o')
    completedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    packageCount = $receipt.Count
    packages = @($receipt)
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $receiptPath -Encoding utf8
Write-Host "Published $($receipt.Count) packages to $Source. Receipt: $receiptPath"
