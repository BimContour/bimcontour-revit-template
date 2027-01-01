#Requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Directory]::CreateTempSubdirectory('watch-').FullName
$state = @{ tick = 0; calls = [Collections.Generic.List[string]]::new() }
Push-Location $root
try {
    New-Item -ItemType Directory -Path src/Example.Revit.Host, src/Example.Revit.Host/obj | Out-Null
    New-Item -ItemType File -Path global.json | Out-Null
    $wait = {
        switch (++$state.tick) {
            1 { Set-Content src/Example.Revit.Host/obj/ignored.cs 'generated' }
            2 { Set-Content src/View.xaml 'first' }
            3 { Set-Content src/View.xaml.cs 'second' }
            6 { Set-Content src/Example.Revit.Host/Host.cs 'broken' }
            8 { Set-Content src/Fixed.cs 'fixed' }
            10 { throw 'End fixture' }
        }
    }
    $make = {
        param($Task, $Version)
        $state.calls.Add("$Task $Version")
        if ($state.tick -eq 7) { throw 'Expected compiler failure' }
    }
    try {
        & "$PSScriptRoot/watch.ps1" -Target REVIT=24 -Wait $wait -RunMake $make -WarningVariable messages
    } catch {
        if ($_.Exception.Message -ne 'End fixture') { throw }
    }
    if (($state.calls -join ',') -ne 'build REVIT=24,deploy REVIT=24,build REVIT=24,build REVIT=24,deploy REVIT=24') {
        throw "Unexpected deployment sequence: $($state.calls)"
    }
    if (!($messages -match 'Restart Revit') -or !($messages -match 'failed')) { throw 'Missing watch diagnostics' }
    Write-Host 'Watch fixtures passed.'
}
finally {
    Pop-Location
    if ((Split-Path $root) -eq [IO.Path]::GetTempPath().TrimEnd('\','/') -and (Split-Path $root -Leaf) -like 'watch-*') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
