#Requires -Version 7.3
# Keep inspection separate from rendering. Never return manifest values, file names or discovery data.
function Get-PlatformHealth {
    param(
        [string]$Platform,
        [int[]]$Years,
        [string]$ProgramFiles,
        [string[]]$AddinRoots,
        [string]$BridgeRoot,
        [string]$SdkVersion,
        [string]$RequiredSdk,
        [int[]]$RevitProcesses
    )

    function New-Finding($Status, $Code, $Message, $Year = $null) {
        [pscustomobject]@{ status = $Status; code = $Code; year = $Year; message = $Message }
    }

    if ($SdkVersion -match '^\d+\.\d+\.\d+$' -and ([version]$SdkVersion).Major -eq ([version]$RequiredSdk).Major -and
        [version]$SdkVersion -ge [version]$RequiredSdk) {
        New-Finding ok sdk "Selected .NET SDK $SdkVersion."
    } else {
        New-Finding error sdk "Install the .NET SDK required by global.json ($RequiredSdk or a compatible feature band)."
    }

    $foundRevit = $false
    $prefix = "$Platform.Revit."
    foreach ($year in $Years) {
        $installed = Test-Path -LiteralPath (Join-Path $ProgramFiles "Autodesk/Revit $year/Revit.exe") -PathType Leaf
        if ($installed) {
            $foundRevit = $true
            New-Finding ok revit 'Revit found in the default installation folder.' $year
        } elseif ($Years.Count -eq 1) {
            New-Finding warning revit.missing 'Check the installation path or select an installed year.' $year
        }

        $ids = @{}
        $assemblies = @{}
        $registrations = 0
        foreach ($root in $AddinRoots) {
            $folder = Join-Path $root $year
            try {
                if (!(Test-Path -LiteralPath $folder)) { continue }
                $files = Get-ChildItem -LiteralPath $folder -Filter '*.addin' -File -ErrorAction Stop
            } catch {
                New-Finding warning manifest.access 'Check read permissions for the Revit Addins folder.' $year
                continue
            }
            foreach ($file in $files) {
                try {
                    $xml = [xml]::new()
                    $xml.XmlResolver = $null
                    $xml.Load($file.FullName)
                    $entries = $xml.SelectNodes('/RevitAddIns/AddIn')
                    if (!$entries.Count) { throw 'Empty manifest' }
                    foreach ($entry in $entries) {
                        $target = ([string]$entry.Assembly).Trim().Trim('"')
                        if (!$target) { throw 'Missing assembly' }
                        $leaf = [IO.Path]::GetFileName($target)
                        if (!$leaf.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -and
                            !$file.Name.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { continue }
                        $id = [guid]$entry.AddInId
                        if ($id -eq [guid]::Empty) { throw 'Missing registration ID' }
                        $registrations++
                        if ($ids.ContainsKey($id)) {
                            New-Finding error manifest.duplicate 'Remove the duplicate AddInId registration before starting Revit.' $year
                        }
                        $ids[$id] = $true
                        if ($assemblies.ContainsKey($leaf) -and $assemblies[$leaf] -ne $file.FullName) {
                            New-Finding error assembly.duplicate 'Keep only one active deployment of the same host per year.' $year
                        }
                        $assemblies[$leaf] = $file.FullName
                        $path = [IO.Path]::GetFullPath($target, $folder)
                        if ($path.StartsWith('\\')) {
                            New-Finding warning assembly.remote 'Verify the remote assembly manually.' $year
                        } elseif (![IO.File]::Exists($path)) {
                            New-Finding error assembly.missing 'Rebuild or reinstall the host. Its registered DLL is missing.' $year
                        } else {
                            New-Finding ok assembly 'Registered host DLL exists.' $year
                        }
                    }
                } catch {
                    if ($file.Name.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
                        New-Finding error manifest.invalid 'Repair the platform manifest XML, AddInId and assembly path.' $year
                    }
                }
            }
        }
        if ($installed -and !$registrations) {
            New-Finding warning manifest.missing 'Deploy the host or install the standalone package for this year.' $year
        }
    }
    if (!$foundRevit -and $Years.Count -gt 1) {
        New-Finding warning revit.missing 'No supported Revit installation found in the default folders.'
    }

    try {
        $sessions = @()
        if (Test-Path -LiteralPath $BridgeRoot) {
            $sessions = @(Get-ChildItem -LiteralPath $BridgeRoot -Filter '*.json' -File -ErrorAction Stop)
        }
        if (!$sessions.Count) { New-Finding info bridge.none 'No MCP session advertised. Start the optional bridge in Revit if needed.' }
        foreach ($session in $sessions) {
            try {
                $data = Get-Content -LiteralPath $session.FullName -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop
                if ([int]$data.port -lt 1 -or [int]$data.port -gt 65535 -or [string]::IsNullOrWhiteSpace($data.token)) {
                    throw 'Invalid session'
                }
                if ([int]$data.processId -notin $RevitProcesses) {
                    New-Finding warning bridge.stale 'A discovery record has no matching Revit process. Restart the bridge.'
                } else {
                    New-Finding ok bridge 'A session advertises a running Revit process.'
                }
            } catch {
                New-Finding warning bridge.invalid 'Unreadable session record. Restart the MCP bridge to regenerate it.'
            }
        }
    } catch {
        New-Finding warning bridge.access 'Check read permissions for the bridge discovery folder.'
    }
}
