[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z_][A-Za-z0-9_]*$')]
    [string]$Name,

    [Parameter(Mandatory = $true)]
    [string]$Module,

    [string]$PlatformName
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $hostProject = Get-ChildItem -Path src -Recurse -File -Filter '*Host.csproj' |
        Where-Object { $_.Name.EndsWith('.Revit.Host.csproj', [StringComparison]::OrdinalIgnoreCase) } |
        Select-Object -First 1
    if (-not $hostProject) { throw 'Cannot find src/*.Revit.Host.csproj. Run this script from a generated BimContour Revit template.' }
    if (-not $PlatformName) { $PlatformName = $hostProject.BaseName -replace '\.Revit\.Host$', '' }

    $moduleDirectory = Join-Path 'src' "$PlatformName.Revit.$Module"
    if (-not (Test-Path (Join-Path $moduleDirectory "$PlatformName.Revit.$Module.csproj"))) {
        throw "Module $Module was not found at $moduleDirectory."
    }

    $target = Join-Path $moduleDirectory 'Commands'
    & dotnet new bim-revit-command -n $Name --PlatformName $PlatformName --Module $Module -o $target
    if ($LASTEXITCODE -ne 0) { throw 'dotnet new bim-revit-command failed. Install the templates with dotnet new install <template-repository>.' }

    Write-Host "Command $Name created in $target. Add it to the ribbon if it should be visible there."
}
finally {
    Pop-Location
}
