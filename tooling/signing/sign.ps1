# Signs the newest deployed BimContour.Revit.Host DLL with the local code-signing certificate.
# Run once after `make deploy` (or `dotnet build ... -c Debug.R<year>`), then restart Revit.
#
# Why only the host DLL: Revit's add-in security dialog checks the assembly named in the .addin
# manifest. Plugin modules are loaded by the host (not by Revit's manifest loader), so signing the
# host DLL fills the "Разработчик" / "Сертиф. орган" columns for the single add-in entry.
#
# Usage:  powershell -ExecutionPolicy Bypass -File tooling/signing/sign.ps1 [-RevitYear 2024]
param(
    [string]$RevitYear = "2024",
    [string]$PfxPath = "$PSScriptRoot\certs\bimcontour.pfx",
    [string]$Password = "bimcontour-dev"
)

$ErrorActionPreference = "Stop"

$signTool = Get-Command signtool.exe -ErrorAction SilentlyContinue
if (-not $signTool) {
    throw "signtool.exe not found. Install the Windows SDK (or add its bin to PATH)."
}

if (-not (Test-Path $PfxPath)) {
    throw "Certificate not found: $PfxPath. Run new-cert.ps1 first."
}

$hostRoot = Join-Path $env:APPDATA "Autodesk\Revit\Addins\$RevitYear\BimContour.Revit.Host"
if (-not (Test-Path $hostRoot)) {
    throw "BimContour.Revit.Host is not deployed for Revit ${RevitYear}: $hostRoot"
}

# Resolve the DLL from the .addin manifest — it is authoritative: the versioned debug deploy
# leaves stale copies next to the fresh stamped folder, and "newest by timestamp" can pick the
# wrong one. Fall back to the newest DLL only if the manifest is missing or unparsable.
$addinsRoot = Split-Path $hostRoot -Parent
$manifestPath = Join-Path $addinsRoot "$(Split-Path $hostRoot -Leaf).addin"
$dll = $null
if (Test-Path $manifestPath) {
    try {
        [xml]$manifest = Get-Content $manifestPath -Raw
        $assembly = $manifest.RevitAddIns.AddIn.Assembly
        $dllPath = Join-Path $addinsRoot $assembly
        if (Test-Path $dllPath) {
            $dll = Get-Item $dllPath
        }
    }
    catch {
        Write-Warning "Could not parse $manifestPath, falling back to the newest DLL."
    }
}

if (-not $dll) {
    $dll = Get-ChildItem $hostRoot -Filter "BimContour.Revit.Host.dll" -Recurse |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}

if (-not $dll) {
    throw "BimContour.Revit.Host.dll not found under $hostRoot"
}

& $signTool.Source sign /f $PfxPath /p $Password /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 $dll.FullName

Write-Host "Signed: $($dll.FullName)"
