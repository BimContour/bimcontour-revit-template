# Signs one file with the production Authenticode certificate supplied through CI secrets.
#
# Отличие от sign.ps1: там локальный самоподписанный сертификат для отладочного деплоя,
# здесь — публичный сертификат УЦ для релиза. .pfx передаётся base64-строкой из GitHub
# Secrets, чтобы бинарник с закрытым ключом никогда не попадал в репозиторий.
#
# Требуется публичный сертификат подписи кода (DigiCert / SSL.com / Sectigo и т.п.):
# самоподписанный Revit всё равно покажет «неизвестный издатель». Сертификат кладётся
# в секреты CODE_SIGNING_PFX_BASE64 (base64 от .pfx) и CODE_SIGNING_PFX_PASSWORD.
#
# Usage (CI):
#   ./tooling/signing/sign-ci.ps1 -File <path> -PfxBase64 $env:PFX -Password $env:PASS
param(
    [Parameter(Mandatory)] [string] $File,
    [Parameter(Mandatory)] [string] $PfxBase64,
    [Parameter(Mandatory)] [string] $Password,
    [string] $TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $File)) {
    throw "File not found: $File"
}

# signtool поставляется Windows SDK; подкаталог с версией на разных образах раннера разный.
$signtool = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending |
    Select-Object -First 1
if (-not $signtool) {
    throw "signtool.exe not found. Install the Windows SDK."
}

$pfx = Join-Path ([System.IO.Path]::GetTempPath()) ("codesign-" + [guid]::NewGuid().ToString("N") + ".pfx")
try {
    [System.IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($PfxBase64))
    & $signtool.FullName sign /f $pfx /p $Password /fd SHA256 /tr $TimestampUrl /td SHA256 $File
    if ($LASTEXITCODE -ne 0) {
        throw "signtool failed with exit code $LASTEXITCODE"
    }
    Write-Host "Signed: $File"
}
finally {
    if (Test-Path $pfx) {
        Remove-Item $pfx -Force
    }
}
