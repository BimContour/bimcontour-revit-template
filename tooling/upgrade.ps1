[CmdletBinding()]
param(
    [string]$WorkingDirectory = (Get-Location).Path,
    [string]$Project,
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+([.-][0-9A-Za-z.-]+)?$')]
    [string]$Version,
    [switch]$Preview,
    [switch]$Apply,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
if ($Apply -and $Preview) { throw 'Choose either -Preview or -Apply, not both.' }
$applyChanges = [bool]$Apply

if ($Project) {
    $projectPath = if ([IO.Path]::IsPathRooted($Project)) { $Project } else { Join-Path $WorkingDirectory $Project }
    $projects = @(Get-Item -LiteralPath $projectPath)
} else {
    $projects = @(Get-ChildItem -LiteralPath $WorkingDirectory -Filter '*.csproj' -File |
        Where-Object { [IO.File]::ReadAllText($_.FullName) -match 'Sdk="BimContour\.Revit\.Sdk/' })
}
if ($projects.Count -eq 0) { throw 'No versioned BimContour.Revit.Sdk project was found. Source-template projects keep their existing source/submodule workflow and are not modified.' }

$changes = New-Object System.Collections.Generic.List[object]
$conflicts = New-Object System.Collections.Generic.List[object]
$plans = New-Object System.Collections.Generic.List[object]
$fromVersions = @{}

foreach ($projectFile in $projects) {
    $path = $projectFile.FullName
    $text = [IO.File]::ReadAllText($path)
    $sdkMatch = [regex]::Match($text, 'Sdk="BimContour\.Revit\.Sdk/(?<version>[^"]+)"')
    if (!$sdkMatch.Success) {
        if ($Project) { throw "Project '$path' is not a versioned BimContour.Revit.Sdk project." }
        continue
    }
    $current = $sdkMatch.Groups['version'].Value
    $fromVersions[$path] = $current
    $propertyMatch = [regex]::Match($text, '<BimContourVersion>(?<version>[^<]+)</BimContourVersion>')
    $fileConflicts = New-Object System.Collections.Generic.List[object]
    if ($propertyMatch.Success) {
        $declared = $propertyMatch.Groups['version'].Value.Trim()
        if ($declared -ne $current) {
            $fileConflicts.Add([ordered]@{
                file = $path; field = 'BimContourVersion'
                message = "Project pins BimContourVersion '$declared' but references SDK '$current'; resolve the customization before upgrading."
            })
        }
    }
    if ($fileConflicts.Count -gt 0) {
        foreach ($conflict in $fileConflicts) { $conflicts.Add($conflict) }
        continue
    }

    $newText = $text.Replace("Sdk=`"BimContour.Revit.Sdk/$current`"", "Sdk=`"BimContour.Revit.Sdk/$Version`"")
    if ($newText -ne $text) {
        $changes.Add([ordered]@{ file = $path; field = 'Sdk'; before = $current; after = $Version })
    }
    if ($propertyMatch.Success) {
        $declared = $propertyMatch.Groups['version'].Value.Trim()
        if ($declared -ne $Version) {
            $newText = [regex]::Replace($newText, '<BimContourVersion>[^<]+</BimContourVersion>', "<BimContourVersion>$Version</BimContourVersion>")
            $changes.Add([ordered]@{ file = $path; field = 'BimContourVersion'; before = $declared; after = $Version })
        }
    }
    $plans.Add([ordered]@{ path = $path; current = $current; text = $newText })
}

if ($plans.Count -eq 0 -and $conflicts.Count -gt 0) {
    $result = [pscustomobject][ordered]@{ ok = $false; action = if ($applyChanges) { 'apply' } else { 'preview' }; from = $null; to = $Version; upToDate = $false; changes = @(); conflicts = $conflicts.ToArray() }
    if ($Json) { ConvertTo-Json -InputObject $result -Depth 8 } else { $conflicts | ForEach-Object { Write-Host "CONFLICT [$($_.field)] $($_.file): $($_.message)" } }
    exit 1
}

$baseVersion = @($fromVersions.Values | Select-Object -Unique)
if ($baseVersion.Count -gt 1) {
    $conflicts.Add([ordered]@{ file = ($fromVersions.Keys -join ', '); field = 'Sdk'; message = 'Projects in this workspace reference different SDK versions; align them before upgrading.' })
}

# Directory.Packages.props pins shared packages explicitly in advanced/source projects.
$propsCandidates = @()
if (Test-Path -LiteralPath (Join-Path $WorkingDirectory 'Directory.Packages.props')) {
    $propsCandidates += Get-Item -LiteralPath (Join-Path $WorkingDirectory 'Directory.Packages.props')
}
foreach ($propsEntry in $propsCandidates) {
    $propsPath = $propsEntry.FullName
    $propsText = [IO.File]::ReadAllText($propsPath)
    $matches = [regex]::Matches($propsText, '(<PackageVersion\s+Include="BimContour\.Revit\.[^"]+"\s+Version=")(?<version>[^"]+)(")')
    if ($matches.Count -eq 0) { continue }
    $newProps = $propsText
    $fileConflicts = New-Object System.Collections.Generic.List[object]
    $fileChanges = New-Object System.Collections.Generic.List[object]
    foreach ($match in $matches) {
        $old = $match.Groups['version'].Value
        $parts = [regex]::Match($old, '^(?<base>\d+\.\d+\.\d+)(?<suffix>-r\d{2})$')
        if (!$parts.Success) {
            $fileConflicts.Add([ordered]@{ file = $propsPath; field = 'PackageVersion'; message = "Custom BimContour package version '$old' is not a managed <base>-rNN pin; resolve it before upgrading." })
            continue
        }
        $oldBase = $parts.Groups['base'].Value
        if ($baseVersion.Count -eq 1 -and $oldBase -ne $baseVersion[0]) {
            $fileConflicts.Add([ordered]@{ file = $propsPath; field = 'PackageVersion'; message = "Package pin '$old' does not match SDK '$($baseVersion[0])'; resolve the customization before upgrading." })
            continue
        }
        $replacement = "$Version$($parts.Groups['suffix'].Value)"
        if ($old -ne $replacement) {
            $oldToken = $match.Value
            $newToken = $match.Groups[1].Value + $replacement + $match.Groups[2].Value
            $newProps = $newProps.Replace($oldToken, $newToken)
            $fileChanges.Add([ordered]@{ file = $propsPath; field = 'PackageVersion'; before = $old; after = $replacement })
        }
    }
    if ($fileConflicts.Count -gt 0) {
        foreach ($conflict in $fileConflicts) { $conflicts.Add($conflict) }
        continue
    }
    foreach ($change in $fileChanges) { $changes.Add($change) }
    if ($newProps -ne $propsText) { $plans.Add([ordered]@{ path = $propsPath; current = $baseVersion[0]; text = $newProps }) }
}

$fromVersion = if ($baseVersion.Count -eq 1) { $baseVersion[0] } else { ($baseVersion -join ', ') }
$upToDate = $changes.Count -eq 0 -and $conflicts.Count -eq 0
$action = if ($applyChanges) { 'apply' } else { 'preview' }
if ($applyChanges -and $conflicts.Count -eq 0 -and $changes.Count -gt 0) {
    foreach ($plan in $plans) {
        [IO.File]::WriteAllText($plan.path, $plan.text, [Text.UTF8Encoding]::new($false))
    }
}

$result = [pscustomobject][ordered]@{
    ok = ($conflicts.Count -eq 0)
    action = $action
    from = $fromVersion
    to = $Version
    upToDate = $upToDate
    changes = $changes.ToArray()
    conflicts = $conflicts.ToArray()
}
if ($Json) { ConvertTo-Json -InputObject $result -Depth 8 }
elseif ($upToDate) { Write-Host "BimContour SDK is already at $Version; no changes." }
else {
    if ($conflicts.Count -gt 0) {
        $conflicts | ForEach-Object { Write-Host "CONFLICT [$($_.field)] $($_.file): $($_.message)" }
    } else {
        Write-Host "BimContour upgrade $fromVersion -> $Version ($action):"
        $changes | ForEach-Object { Write-Host "  $($_.file): $($_.field) $($_.before) -> $($_.after)" }
        if (!$applyChanges) { Write-Host 'Preview only. Re-run with -Apply to write these version fields.' }
    }
}
if ($conflicts.Count -gt 0) { exit 1 }
