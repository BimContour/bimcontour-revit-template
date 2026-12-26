<#
.SYNOPSIS
    Stages one published Revit add-in payload for the standalone template installer.

.DESCRIPTION
    Nice3point publishes the add-in as a year-specific host folder plus a manifest. The template
    installer keeps that payload isolated from the production BimContour add-in:

      <stage>\BimContour.Revit.Template.addin
      <stage>\BimContour.Revit.Template\BimContour.Revit.Host.dll
      <stage>\BimContour.Revit.Template\... other host and module files, docs-for-user\...

    The staged manifest gets its own AddInId and points at the isolated payload folder. The installer
    places the same layout below each supported Revit year, and places the MCP stdio server inside
    the payload folder where McpMainViewModel.ResolveServerPath finds it.

.EXAMPLE
    ./stage-addin.ps1 `
        -PublishRoot "src/BimContour.Revit.Host/bin/Release.R24/publish" `
        -StageDir "dist/Revit2024"
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PublishRoot,

    [Parameter(Mandatory = $true)]
    [string]$StageDir
)

$ErrorActionPreference = 'Stop'

function Assert([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

$publishRoot = (Resolve-Path -LiteralPath $PublishRoot).Path
$sourceHost = Join-Path $publishRoot 'BimContour.Revit.Host'
$sourceManifest = Join-Path $publishRoot 'BimContour.Revit.Host.addin'
Assert (Test-Path -LiteralPath $sourceHost -PathType Container) "Published host folder not found: $sourceHost"
Assert (Test-Path -LiteralPath $sourceManifest -PathType Leaf) "Published manifest not found: $sourceManifest"

# These names are also used by installer/BimContour.Revit.Template.Setup.iss. The template engine
# replaces the BimContour source name in the script, manifest and installer together.
$payloadName = 'BimContour.Revit.Template'
$manifestName = 'BimContour.Revit.Template.addin'
$manifestId = 'EFBD8397-CA48-485C-9EC9-F7AA375AC6AE'
$manifestDisplayName = 'BimContour.Revit Template'

$stageRoot = [System.IO.Path]::GetFullPath($StageDir)
if (Test-Path -LiteralPath $stageRoot) {
    Remove-Item -LiteralPath $stageRoot -Recurse -Force
}
New-Item -ItemType Directory -Path $stageRoot -Force | Out-Null

$payloadDir = Join-Path $stageRoot $payloadName
Copy-Item -LiteralPath $sourceHost -Destination $payloadDir -Recurse
Assert (Test-Path -LiteralPath (Join-Path $payloadDir 'BimContour.Revit.Host.dll') -PathType Leaf) `
    "Staged payload is missing BimContour.Revit.Host.dll: $payloadDir"

# Do not modify the shared source manifest: it remains the manifest for Debug builds and the
# production consumer. Only this staged distribution gets a distinct identity and payload path.
$manifest = New-Object System.Xml.XmlDocument
$manifest.Load($sourceManifest)
$addIn = $manifest.SelectSingleNode('/RevitAddIns/AddIn')
Assert ($null -ne $addIn) "Published manifest has no /RevitAddIns/AddIn element: $sourceManifest"

$assembly = $addIn.SelectSingleNode('Assembly')
Assert ($null -ne $assembly) "Published manifest has no Assembly element: $sourceManifest"
$assembly.InnerText = "$payloadName\BimContour.Revit.Host.dll"

$identity = $addIn.SelectSingleNode('AddInId')
Assert ($null -ne $identity) "Published manifest has no AddInId element: $sourceManifest"
$identity.InnerText = $manifestId

$displayName = $addIn.SelectSingleNode('Name')
Assert ($null -ne $displayName) "Published manifest has no Name element: $sourceManifest"
$displayName.InnerText = $manifestDisplayName

$manifestPath = Join-Path $stageRoot $manifestName
$manifest.Save($manifestPath)

# Fail in the build job rather than publishing an installer with a manifest that points elsewhere.
$written = New-Object System.Xml.XmlDocument
$written.Load($manifestPath)
Assert ($written.RevitAddIns.AddIn.Assembly -eq "$payloadName\BimContour.Revit.Host.dll") `
    "Staged manifest points at an unexpected assembly: $manifestPath"
Assert ($written.RevitAddIns.AddIn.AddInId -eq $manifestId) "Staged manifest has an unexpected AddInId: $manifestPath"

Write-Host "Staged $manifestDisplayName -> $stageRoot"
