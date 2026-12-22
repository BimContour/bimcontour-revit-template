# Generates a self-signed code-signing certificate and exports it to a .pfx for local development.
# The .pfx holds the private key and must never be committed (gitignored via **/*.pfx).
#
# Usage:  powershell -ExecutionPolicy Bypass -File tooling/signing/new-cert.ps1
param(
    [string]$Subject = "CN=BimContour",
    [string]$Password = "bimcontour-dev",
    [string]$OutputPath = "$PSScriptRoot\certs\bimcontour.pfx",
    [int]$Years = 3
)

$ErrorActionPreference = "Stop"

$outputDir = Split-Path -Parent $OutputPath
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $Subject `
    -CertStoreLocation Cert:\CurrentUser\My `
    -NotAfter (Get-Date).AddYears($Years)

$securePassword = ConvertTo-SecureString -String $Password -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $OutputPath -Password $securePassword

Write-Host "Certificate thumbprint: $($cert.Thumbprint)"
Write-Host "Exported .pfx: $OutputPath"
