[CmdletBinding()]
param(
    [string]$Name,
    [string[]]$Enable,
    [string[]]$Disable,
    [switch]$List,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$brand = 'BimContour'
$hostProject = Get-ChildItem (Join-Path $root 'src') -Directory -Filter '*.Revit.Host' -ErrorAction SilentlyContinue | Select-Object -First 1
if ($hostProject) { $brand = $hostProject.Name -replace '\.Revit\.Host$', '' }
$publicDocuments = [Environment]::GetFolderPath('CommonDocuments')
if ([string]::IsNullOrWhiteSpace($publicDocuments)) { throw 'Public Documents folder is not available.' }
$directory = Join-Path $publicDocuments "$brand\Host"
$path = Join-Path $directory 'module-profiles.json'

function New-DefaultProfiles {
    return @{
        ActiveProfile = 'default'
        Profiles = @{
            default = @{ EnabledModules = @('*'); DisabledModules = @() }
            minimal = @{ EnabledModules = @('bimcontour.sample'); DisabledModules = @() }
        }
    }
}

$data = $null
if (Test-Path -LiteralPath $path) {
    try { $data = Get-Content -Raw -LiteralPath $path | ConvertFrom-Json -AsHashtable }
    catch { throw "Cannot read module profile '$path': $($_.Exception.Message). Fix or remove the file; Revit falls back to the default profile when the file is invalid." }
}
if (!$data) { $data = New-DefaultProfiles }
if (!$data.Profiles) { $data.Profiles = @{} }
if (!$data.Profiles.ContainsKey('default')) { $data.Profiles['default'] = @{ EnabledModules = @('*'); DisabledModules = @() } }
if (!$data.Profiles.ContainsKey('minimal')) { $data.Profiles['minimal'] = @{ EnabledModules = @('bimcontour.sample'); DisabledModules = @() } }
if (!$data.ActiveProfile -or !$data.Profiles.ContainsKey($data.ActiveProfile)) { $data.ActiveProfile = 'default' }
foreach ($profileName in @($data.Profiles.Keys)) {
    $profile = $data.Profiles[$profileName]
    if (!$profile.ContainsKey('EnabledModules')) { $profile['EnabledModules'] = @() }
    if (!$profile.ContainsKey('DisabledModules')) { $profile['DisabledModules'] = @() }
    $profile['EnabledModules'] = @($profile['EnabledModules'])
    $profile['DisabledModules'] = @($profile['DisabledModules'])
}

$changed = $false
if ($Name) {
    if (!$data.Profiles.ContainsKey($Name)) {
        throw "Profile '$Name' does not exist. Available: $($data.Profiles.Keys -join ', '). Create it by editing module-profiles.json."
    }
    if ($data.ActiveProfile -ne $Name) { $data.ActiveProfile = $Name; $changed = $true }
}
$active = $data.Profiles[$data.ActiveProfile]
$enableValues = @($Enable | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
$disableValues = @($Disable | Where-Object { $_ } | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($id in $enableValues) {
    if ($active['EnabledModules'] -notcontains '*') { $active['EnabledModules'] = @($active['EnabledModules']) + $id | Select-Object -Unique }
    $active['DisabledModules'] = @($active['DisabledModules'] | Where-Object { $_ -ne $id })
    $changed = $true
}
foreach ($id in $disableValues) {
    if ($active['DisabledModules'] -notcontains $id) { $active['DisabledModules'] = @($active['DisabledModules']) + $id }
    if ($active['EnabledModules'] -contains $id) { $active['EnabledModules'] = @($active['EnabledModules'] | Where-Object { $_ -ne $id }) }
    if ($active['EnabledModules'] -contains '*') {
        # Keep wildcard and record the exclusion; ModuleProfileSettings.DisabledModules wins.
    }
    $changed = $true
}

if ($changed) {
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $data | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $path -Encoding utf8
}

if ($Json) { ConvertTo-Json -InputObject $data -Depth 8 }
else {
    Write-Host "Module profiles: $path"
    foreach ($profileName in ($data.Profiles.Keys | Sort-Object)) {
        $marker = if ($profileName -eq $data.ActiveProfile) { '*' } else { ' ' }
        $profile = $data.Profiles[$profileName]
        Write-Host "$marker $profileName | enabled: $($profile['EnabledModules'] -join ', ') | disabled: $($profile['DisabledModules'] -join ', ')"
    }
    Write-Host 'Profile changes apply on the next Revit startup. Disabled modules are never instantiated and stay inactive.'
}
