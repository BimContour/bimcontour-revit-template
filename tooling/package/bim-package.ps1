[CmdletBinding()]
param(
    [string]$WorkingDirectory = (Get-Location).Path,
    [string]$Project,
    [string]$Version,
    [string]$Output,
    [string]$Revit,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
if ($Project) {
    $projectPath = if ([IO.Path]::IsPathRooted($Project)) { $Project } else { Join-Path $WorkingDirectory $Project }
} else {
    $candidates = @(Get-ChildItem -LiteralPath $WorkingDirectory -Filter '*.csproj' -File)
    if ($candidates.Count -eq 1) { $projectPath = $candidates[0].FullName }
    else { throw 'Select one SDK project with -Project <path>; no single root .csproj was found.' }
}
if (!(Test-Path -LiteralPath $projectPath)) { throw "Project not found: $projectPath" }
$projectPath = (Resolve-Path -LiteralPath $projectPath).Path
$text = [IO.File]::ReadAllText($projectPath)
$sdkMatch = [regex]::Match($text, 'Sdk="BimContour\.Revit\.Sdk/(?<version>[^"]+)"')
if (!$sdkMatch.Success) {
    throw "Project '$projectPath' is not a versioned BimContour.Revit.Sdk project. Source-template projects keep their existing make/dotnet pack workflow."
}

$revitYear = $null
if ($Revit) { $revitYear = [int]($Revit % 100) }
else {
    $yearMatch = [regex]::Match($text, '<RevitYear>(?<year>\d{2})</RevitYear>')
    $revitYear = if ($yearMatch.Success) { [int]$yearMatch.Groups['year'].Value } else { 24 }
}
if ($revitYear -lt 22 -or $revitYear -gt 27) { throw "Revit year must be 22-27, got $revitYear." }
if (!$Output) { $Output = Join-Path $WorkingDirectory 'artifacts/packages' }
$Output = if ([IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $WorkingDirectory $Output }
New-Item -ItemType Directory -Path $Output -Force | Out-Null

$arguments = @('pack', $projectPath, '-c', 'Release', '-o', $Output, '-p:IsPackable=true', "-p:RevitYear=$revitYear", '-v:minimal')
if ($Version) { $arguments += "-p:Version=$Version" }
Push-Location $WorkingDirectory
try {
    $previousNativePreference = $PSNativeCommandUseErrorActionPreference
    $PSNativeCommandUseErrorActionPreference = $false
    try { $packOutput = & dotnet @arguments 2>&1 | Out-String; $packExit = $LASTEXITCODE }
    finally { $PSNativeCommandUseErrorActionPreference = $previousNativePreference }
    if ($packExit -ne 0) { throw "dotnet pack failed with exit $packExit.`n$packOutput" }
}
finally { Pop-Location }
$package = Get-ChildItem -LiteralPath $Output -Filter '*.nupkg' -File | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (!$package) { throw "dotnet pack succeeded but no .nupkg was written to $Output." }
$result = [ordered]@{
    ok = $true
    project = $projectPath
    sdkVersion = $sdkMatch.Groups['version'].Value
    revitYear = $revitYear
    version = $Version
    package = $package.FullName
}
if ($Json) { ConvertTo-Json -InputObject $result -Depth 5 }
else {
    Write-Host $packOutput
    Write-Host "Packed $($package.Name) -> $($package.FullName)"
}
