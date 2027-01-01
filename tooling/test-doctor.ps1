#Requires -Version 7.3
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/doctor.ps1"
$root = [IO.Directory]::CreateTempSubdirectory('doctor-').FullName
$options = @{
    Platform = 'Northwind'
    Years = @(2024)
    ProgramFiles = $root
    AddinRoots = @("$root/user", "$root/machine")
    BridgeRoot = "$root/bridges"
    SdkVersion = '10.0.401'
    RequiredSdk = '10.0.100'
    RevitProcesses = @(42)
}

function Assert-Report([string[]]$Expected) {
    $result = @(Get-PlatformHealth @options)
    if (Compare-Object $result.code $Expected) { throw "Unexpected findings: $($result.code)" }
    $json = ConvertTo-Json $result
    if ($json -match 'private-value|Northwind|doctor-|\.dll\b') { throw 'Diagnostic data leak' }
}

try {
    $options.SdkVersion = ''
    Assert-Report @('sdk','revit.missing','bridge.none')
    if ((Get-PlatformHealth @options)[0].status -ne 'error') { throw 'Missing SDK was accepted' }
    $options.SdkVersion = '10.0.401'
    $folder = "$root/user/2024"
    New-Item -ItemType Directory -Path "$root/Autodesk/Revit 2024", $folder, "$root/machine/2024", "$root/bridges" | Out-Null
    New-Item -ItemType File -Path "$root/Autodesk/Revit 2024/Revit.exe" | Out-Null
    Assert-Report @('sdk','revit','manifest.missing','bridge.none')
    $file = "$folder/Northwind.Revit.Host.addin"
    $xml = '<RevitAddIns><AddIn><Assembly>Northwind.Revit.Host.dll</Assembly><AddInId>5fcc609a-d411-4b6a-91ad-602a47baeb67</AddInId></AddIn></RevitAddIns>'
    Set-Content $file $xml
    Assert-Report @('sdk','revit','assembly.missing','bridge.none')
    New-Item -ItemType File -Path "$folder/Northwind.Revit.Host.dll" | Out-Null
    Set-Content "$root/bridges/private-value.json" '{"port":1234,"processId":42,"token":"private-value","document":"private-value"}'
    Assert-Report @('sdk','revit','assembly','bridge')
    Copy-Item $file "$root/machine/2024"
    $options.RevitProcesses = @()
    Assert-Report @('sdk','revit','assembly','manifest.duplicate','assembly.duplicate','assembly.missing','bridge.stale')
    Set-Content $file '<invalid'
    Set-Content "$root/bridges/private-value.json" 'private-value'
    Assert-Report @('sdk','revit','manifest.invalid','assembly.missing','bridge.invalid')
    Write-Host 'Doctor fixtures passed.'
}
finally {
    if ((Split-Path $root) -eq [IO.Path]::GetTempPath().TrimEnd('\','/') -and (Split-Path $root -Leaf) -like 'doctor-*') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
