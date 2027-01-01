# Run against a staged Release payload. Extend these checks with module-specific expectations.
param([Parameter(Mandatory)][string]$Payload)
$ErrorActionPreference = 'Stop'
foreach ($file in 'PlatformBrand.Revit.ExampleModule.dll','docs-for-user/ExampleModule/01. Getting started.md') {
    if (!(Test-Path -LiteralPath (Join-Path $Payload $file) -PathType Leaf)) { throw "Missing $file" }
}
