#Requires -Version 7.3
[CmdletBinding()]
param(
    [ValidateSet('22','23','24','25','26','27')]
    [string]$Revit = '24'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$source = Split-Path $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ('bc-' + [IO.Path]::GetRandomFileName())
$previousHome = $env:DOTNET_CLI_HOME
$previousPackages = $env:NUGET_PACKAGES
$brand = 'Northwind.Revit'
$hostName = "$brand.Host"
$project = "src/$hostName/$hostName.csproj"

function Read-Registration([string]$Path) {
    $document = [xml](Get-Content -LiteralPath $Path -Raw)
    $entry = $document.RevitAddIns.AddIn
    if ($entry.FullClassName -ne "$hostName.Application" -or [guid]$entry.AddInId -eq [guid]::Empty) {
        throw "Unexpected host registration in $Path"
    }
    return $entry
}

New-Item -ItemType Directory -Path $work | Out-Null
Push-Location $source
try {
    # Never install development templates into the developer's template registry.
    $env:DOTNET_CLI_HOME = Join-Path $work 'cli'
    if (!$env:NUGET_PACKAGES) { $env:NUGET_PACKAGES = Join-Path $HOME '.nuget/packages' }
    dotnet new install $source
    Set-Location $work
    & "$source/bim.ps1" new platform Northwind
    Set-Location "$work/Northwind"
    ./bim.ps1 add module WallChecker
    ./bim.ps1 add command CheckWalls -Module WallChecker
    $module = "src/$brand.WallChecker"
    foreach ($file in @("$module/Commands/CheckWalls.cs", "$module/WallCheckerPlugin.cs", "$brand.slnx", $project)) {
        if ((Get-Content $file -Raw) -notmatch 'Northwind\.Revit\.WallChecker') { throw "Missing module in $file" }
    }
    $original = Read-Registration "src/$hostName/$hostName.addin"
    $flags = @('-p:LaunchRevit=false', '-p:DeployAddin=false', '-v:q')
    # Use distinct output trees to avoid leftover MCP binaries masking packaging failures.
    dotnet build "$brand.slnx" -c "Debug.R$Revit" @flags -p:NorthwindIncludeMcp=false -p:PublishAddin=false -p:DevStamp=42
    $debug = "src/$hostName/bin/Debug.R$Revit"
    if (!(Test-Path "$debug/$brand.WallChecker.42.dll") -or !(Test-Path "$debug/$brand.Sample.42.dll") -or
        (Test-Path "$debug/$brand.ParameterChecker*.dll") -or (Test-Path "$debug/$brand.Mcp*.dll")) {
        throw 'Unexpected module set in the MCP-disabled host'
    }

    dotnet build $project -c "Release.R$Revit" @flags
    $publish = "src/$hostName/bin/Release.R$Revit/publish"
    ./tooling/seal/seal-modules.ps1 -PublishDir "$publish/$hostName" -RevitVersion "20$Revit"
    $stage = Join-Path $work "dist/Revit20$Revit"
    ./tooling/release/stage-addin.ps1 -PublishRoot $publish -StageDir $stage
    $staged = Read-Registration "$stage/$brand.Template.addin"
    & "$module/test-module.ps1" -Payload "$stage/$brand.Template"
    $ids = @($original.AddInId, $staged.AddInId, '4BD718DF-03F7-4875-B754-2811BF39772F', 'EFBD8397-CA48-485C-9EC9-F7AA375AC6AE')
    if (($ids | Sort-Object -Unique).Count -ne 4 -or $staged.Assembly -ne "$brand.Template\$hostName.dll") {
        throw 'The generated manifests must have independent identities and a valid target'
    }
    foreach ($name in 'Host','WallChecker','Sample','Mcp','RibbonSettings','Abstractions','Platform') {
        if (!(Test-Path "$stage/$brand.Template/$brand.$name.dll")) { throw "Missing staged module $name" }
    }
    if (Test-Path "$stage/$brand.Template/$brand.ParameterChecker.dll") {
        throw 'ParameterChecker must not be shipped in the template payload'
    }
    if (@(Get-ChildItem "$stage/$brand.Template/docs-for-user/Sample" -Filter '*.md' -ErrorAction SilentlyContinue).Count -lt 1) {
        throw 'Missing staged Sample help'
    }
    $installer = Get-Content "installer/$brand.Template.Setup.iss" -Raw
    dotnet publish "src/$brand.Mcp.Server" -c Release -o "$work/dist/McpServer" -v:q
    if (!(Test-Path "$work/dist/McpServer/$brand.Mcp.Server.exe")) { throw 'Missing stdio server' }
    if ($installer.Contains('647B4BE3-0A00-4A16-B59C-01D34BBED025')) { throw 'Installer AppId was not renamed' }
    foreach ($inputPath in @("Revit20$Revit\$brand.Template.addin", "Revit20$Revit\$brand.Template\*", 'McpServer\*')) {
        if (!$installer.Contains('Source: "dist\' + $inputPath + '"')) { throw "Missing installer input $inputPath" }
    }
    Write-Host "Generated template verified for Revit 20$Revit"
}
finally {
    Pop-Location
    $env:DOTNET_CLI_HOME = $previousHome
    $env:NUGET_PACKAGES = $previousPackages
    if ((Resolve-Path -LiteralPath $work).Path -eq $work -and (Split-Path $work) -eq [IO.Path]::GetTempPath().TrimEnd('\','/')) {
        Remove-Item -LiteralPath $work -Recurse -Force
    }
}
