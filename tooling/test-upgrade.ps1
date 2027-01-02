#Requires -Version 7.3
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$bim = Join-Path $root 'bim.ps1'
$pwsh = (Get-Command pwsh -ErrorAction SilentlyContinue).Source
if (-not $pwsh) { throw 'pwsh 7.3+ is required.' }
$work = Join-Path ([IO.Path]::GetTempPath()) ('bimcontour-upgrade-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null

function New-PreviousProject([string]$Directory, [string]$DeclaredVersion = '0.5.0') {
    New-Item -ItemType Directory -Path $Directory -Force | Out-Null
    @"
<Project Sdk="BimContour.Revit.Sdk/0.5.0">
  <PropertyGroup>
    <RevitYear>24</RevitYear>
    <BimContourVersion>$DeclaredVersion</BimContourVersion>
    <AssemblyName>Acme.Custom</AssemblyName>
  </PropertyGroup>
</Project>
"@ | Set-Content -LiteralPath (Join-Path $Directory 'Acme.Custom.csproj') -Encoding utf8
    @'
<Project>
  <ItemGroup>
    <PackageVersion Include="BimContour.Revit.Abstractions" Version="0.5.0-r24" />
    <PackageVersion Include="BimContour.Revit.Ui" Version="0.5.0-r24" />
    <PackageVersion Include="Other.Package" Version="7.0.0" />
  </ItemGroup>
</Project>
'@ | Set-Content -LiteralPath (Join-Path $Directory 'Directory.Packages.props') -Encoding utf8
    $moduleDir = Join-Path $Directory 'src/Acme.Custom'
    New-Item -ItemType Directory -Path $moduleDir -Force | Out-Null
    "public sealed class CustomModule { public string Marker => `"keep-custom-module`"; }" |
        Set-Content -LiteralPath (Join-Path $moduleDir 'CustomModule.cs') -Encoding utf8
    '{"theme":"custom","rules":["keep-setting"]}' |
        Set-Content -LiteralPath (Join-Path $Directory 'settings.json') -Encoding utf8
    @'
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns><AddIn Type="Application"><Name>Acme</Name><Assembly>Acme.dll</Assembly><AddInId>11111111-2222-3333-4444-555555555555</AddInId><FullClassName>Acme.Application</FullClassName></AddIn></RevitAddIns>
'@ | Set-Content -LiteralPath (Join-Path $Directory 'Acme.Custom.addin') -Encoding utf8
}

function Invoke-Bim([string]$Directory, [string[]]$Arguments) {
    Push-Location $Directory
    try {
        $output = & $pwsh -NoProfile -File $bim @Arguments 2>&1 | Out-String
        return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Text = $output }
    }
    finally { Pop-Location }
}

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

try {
    $previous = Join-Path $work 'previous'
    New-PreviousProject $previous
    $customBefore = @{}
    foreach ($relative in 'src/Acme.Custom/CustomModule.cs','settings.json','Acme.Custom.addin') {
        $customBefore[$relative] = Get-Content -Raw -LiteralPath (Join-Path $previous $relative)
    }
    $projectPath = Join-Path $previous 'Acme.Custom.csproj'
    $propsPath = Join-Path $previous 'Directory.Packages.props'
    $projectBefore = Get-Content -Raw -LiteralPath $projectPath
    $propsBefore = Get-Content -Raw -LiteralPath $propsPath

    $preview = Invoke-Bim $previous @('upgrade', '-Version', '1.0.0', '-Preview', '-Json')
    Assert ($preview.ExitCode -eq 0) "Upgrade preview failed: $($preview.Text)"
    $plan = $preview.Text | ConvertFrom-Json
    Assert ($plan.ok -and $plan.from -eq '0.5.0' -and $plan.to -eq '1.0.0' -and !$plan.upToDate) 'Preview did not describe the 0.5.0 -> 1.0.0 plan.'
    Assert ($plan.changes.Count -ge 4) 'Preview did not list SDK/property/package changes.'
    Assert ((Get-Content -Raw -LiteralPath $projectPath) -eq $projectBefore) 'Preview modified the project file.'
    Assert ((Get-Content -Raw -LiteralPath $propsPath) -eq $propsBefore) 'Preview modified Directory.Packages.props.'

    $apply = Invoke-Bim $previous @('upgrade', '-Version', '1.0.0', '-Apply', '-Json')
    Assert ($apply.ExitCode -eq 0) "Upgrade apply failed: $($apply.Text)"
    $applied = $apply.Text | ConvertFrom-Json
    Assert ($applied.ok -and $applied.action -eq 'apply') 'Apply result was not ok.'
    $projectAfter = Get-Content -Raw -LiteralPath $projectPath
    $propsAfter = Get-Content -Raw -LiteralPath $propsPath
    Assert ($projectAfter -match 'Sdk="BimContour\.Revit\.Sdk/1\.0\.0"' -and $projectAfter -match '<BimContourVersion>1\.0\.0</BimContourVersion>') 'Project version fields were not upgraded.'
    Assert ($propsAfter -match 'BimContour\.Revit\.Abstractions" Version="1\.0\.0-r24"' -and $propsAfter -match 'BimContour\.Revit\.Ui" Version="1\.0\.0-r24"') 'Infrastructure package pins were not upgraded with the r24 suffix.'
    Assert ($propsAfter -match 'Other\.Package" Version="7\.0\.0"') 'Unrelated package pin was modified.'
    foreach ($relative in $customBefore.Keys) {
        $now = Get-Content -Raw -LiteralPath (Join-Path $previous $relative)
        Assert ($now -eq $customBefore[$relative]) "Customization '$relative' was modified by upgrade."
    }

    $again = Invoke-Bim $previous @('upgrade', '-Version', '1.0.0', '-Apply', '-Json')
    Assert ($again.ExitCode -eq 0) "Second idempotent run failed: $($again.Text)"
    $second = $again.Text | ConvertFrom-Json
    Assert ($second.ok -and $second.upToDate -and $second.changes.Count -eq 0) 'Second run was not idempotent.'
    Assert ((Get-Content -Raw -LiteralPath $projectPath) -eq $projectAfter -and (Get-Content -Raw -LiteralPath $propsPath) -eq $propsAfter) 'Second run changed files.'

    $conflicting = Join-Path $work 'conflicting'
    New-PreviousProject $conflicting '0.5.1-custom'
    $conflictProject = Join-Path $conflicting 'Acme.Custom.csproj'
    $conflictProps = Join-Path $conflicting 'Directory.Packages.props'
    $conflictBefore = Get-Content -Raw -LiteralPath $conflictProject
    $conflictPropsBefore = Get-Content -Raw -LiteralPath $conflictProps
    $conflictRun = Invoke-Bim $conflicting @('upgrade', '-Version', '1.0.0', '-Apply', '-Json')
    Assert ($conflictRun.ExitCode -eq 1) "Conflicting customization was not rejected (exit $($conflictRun.ExitCode))."
    $conflictResult = $conflictRun.Text | ConvertFrom-Json
    Assert (!$conflictResult.ok -and $conflictResult.conflicts.Count -gt 0 -and $conflictResult.changes.Count -eq 0) 'Conflict plan was not explicit.'
    Assert ((Get-Content -Raw -LiteralPath $conflictProject) -eq $conflictBefore) 'Conflicting project was modified.'
    Assert ((Get-Content -Raw -LiteralPath $conflictProps) -eq $conflictPropsBefore) 'Directory.Packages.props was modified despite conflict.'
    Assert ($conflictResult.conflicts[0].message -match 'BimContourVersion|SDK') 'Conflict reason did not identify the version mismatch.'

    $nonSdk = Join-Path $work 'source'
    New-Item -ItemType Directory -Path $nonSdk | Out-Null
    '<Project Sdk="Nice3point.Revit.Sdk"><PropertyGroup><Version>0.3.0</Version></PropertyGroup></Project>' |
        Set-Content -LiteralPath (Join-Path $nonSdk 'Source.csproj') -Encoding utf8
    $sourceRun = Invoke-Bim $nonSdk @('upgrade', '-Version', '1.0.0', '-Preview', '-Json')
    Assert ($sourceRun.ExitCode -ne 0) 'Source-template project was treated as an SDK consumer.'
    Assert ((Get-Content -Raw -LiteralPath (Join-Path $nonSdk 'Source.csproj')) -match 'Nice3point\.Revit\.Sdk') 'Source-template project was modified.'

    Write-Host 'Upgrade fixtures passed: preview, apply, conflict, idempotent second run, source-project preservation.'
}
finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}

# The last scenario intentionally invokes the CLI with a non-zero exit code. PowerShell keeps
# $LASTEXITCODE from that child process, which would otherwise fail a successful fixture run in CI.
exit 0
