#Requires -Version 7.3
[CmdletBinding()]
param(
    [Parameter(Position=0)]
    [ValidateSet('help','doctor','new','add','build','deploy','test','watch')]
    [string]$Command = 'help',
    [Parameter(Position=1)]
    [ValidateSet('platform','module','command')]
    [string]$Kind,
    [Parameter(Position=2)]
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*$')]
    [string]$Name,
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*$')]
    [string]$Module,
    [ValidatePattern('^(20)?2[2-7]$')]
    [string]$Revit,
    [switch]$Json
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if ($Json -and $Command -ne 'doctor') { throw 'Only doctor supports -Json.' }
if ($Command -eq 'help') {
    @'
./bim.ps1 new platform Northwind
./bim.ps1 add module WallChecker
./bim.ps1 add command CheckWalls -Module WallChecker
./bim.ps1 doctor [-Revit 2024] [-Json]
./bim.ps1 build|deploy|watch -Revit 2024
./bim.ps1 test
Install templates once with dotnet new install <template-repository>.
Deploy and watch update the current user's add-in registration.
'@
    return
}
if ($Command -eq 'new') {
    if ($Kind -ne 'platform' -or !$Name) { throw 'Expected new platform <Name>.' }
    dotnet new bim-revit-platform -n $Name -o $Name
    return
}

Push-Location $PSScriptRoot
try {
    if ($Revit) { $year = 2000 + ([int]$Revit % 100) }
    switch ($Command) {
        doctor {
            . ./tooling/doctor.ps1
            $sdk = ''
            try { $sdk = dotnet --version 2>$null } catch { $sdk = '' }
            $platform = (Get-Item src/*.Revit.Host/*.Revit.Host.csproj).BaseName -replace '\.Revit\.Host$',''
            $options = @{
                Platform = $platform
                Years = if ($Revit) { @($year) } else { 2022..2027 }
                ProgramFiles = $env:ProgramFiles
                AddinRoots = @("$env:APPDATA\Autodesk\Revit\Addins", "$env:ProgramData\Autodesk\Revit\Addins")
                BridgeRoot = "$env:LOCALAPPDATA\$platform\bridges"
                SdkVersion = "$sdk"
                RequiredSdk = (Get-Content global.json -Raw | ConvertFrom-Json).sdk.version
                RevitProcesses = @(Get-Process Revit -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Id)
            }
            $findings = @(Get-PlatformHealth @options)
            if ($Json) {
                ConvertTo-Json -InputObject $findings
            } else {
                $findings | ForEach-Object { "[$($_.status)] $($_.year) $($_.code) - $($_.message)" }
            }
            if ($findings.status -contains 'error') { exit 1 }
        }
        add {
            if ($Kind -eq 'module' -and $Name) { ./tooling/new-module.ps1 -Name $Name }
            elseif ($Kind -eq 'command' -and $Name -and $Module) { ./tooling/new-command.ps1 -Name $Name -Module $Module }
            else { throw 'Expected add module <Name> or add command <Name> -Module <Module>.' }
        }
        test { make test }
        default {
            if (!$Revit) { throw 'Select the target year with -Revit 2024.' }
            $target = "REVIT=$($year % 100)"
            if ($Command -eq 'watch') { ./tooling/watch.ps1 -Target $target }
            else { make $Command $target }
        }
    }
}
finally {
    Pop-Location
}
