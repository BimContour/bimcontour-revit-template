#Requires -Version 7.3
param(
    [Parameter(Mandatory)][ValidatePattern('^REVIT=2[2-7]$')][string]$Target,
    [scriptblock]$Wait = { Start-Sleep -Milliseconds 600 },
    [scriptblock]$RunMake = { param($Task, $Version) make $Task $Version }
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

# Poll source metadata so a long build cannot overflow a file watcher queue.
function Get-SourceState([string]$Directory) {
    foreach ($path in [IO.Directory]::EnumerateFiles($Directory)) {
        if ($path -match '\.(cs|xaml|csproj|props|targets|json|addin|resx|png|ico|md|slnx)$' -and
            $path -notmatch '_wpftmp\.csproj$') {
            "$path|$([IO.File]::GetLastWriteTimeUtc($path).Ticks)"
        }
    }
    foreach ($child in [IO.Directory]::EnumerateDirectories($Directory)) {
        if ([IO.Path]::GetFileName($child) -in 'bin','obj','.git','.vs','TestResults') { continue }
        if ([IO.File]::GetAttributes($child) -band [IO.FileAttributes]::ReparsePoint) { continue }
        Get-SourceState $child
    }
}

function Get-WatchSnapshot {
    Get-SourceState (Resolve-Path src).Path
    foreach ($file in Get-ChildItem -File -Path '*.props','*.targets','*.slnx','global.json') {
        "$($file.FullName)|$($file.LastWriteTimeUtc.Ticks)"
    }
}

Write-Host "Watching src for $Target. Save a file to deploy. Press Ctrl+C to stop."
$last = @(Get-WatchSnapshot)
while ($true) {
    & $Wait
    $next = @(Get-WatchSnapshot)
    $delta = Compare-Object $last $next
    if (!$delta) { continue }
    & $Wait
    $stable = @(Get-WatchSnapshot)
    if (Compare-Object $next $stable) { continue }
    $last = $stable
    if ($delta.InputObject -match '\.Revit\.(Host|Platform|Abstractions|HotReload\.Core)\\|\.(props|targets|addin|csproj|slnx)\|') {
        Write-Warning 'Host, shared contract or build configuration changed. Restart Revit after deployment.'
    }
    try {
        # Compile the complete solution before allowing the host to update the manifest.
        & $RunMake build $Target
        & $RunMake deploy $Target
        Write-Host 'Deployed. Reopen the command from the ribbon.'
    } catch {
        Write-Warning 'Build or deployment failed. Review the build output and save again to retry.'
    }
}
