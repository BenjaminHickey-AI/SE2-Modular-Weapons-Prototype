# Read-only. Only inspect the SE2 process and its MSW logs, never world files.
[CmdletBinding()]
param([string]$LogPath)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'ModularShipWeapons'
$target = Join-Path $project 'bin\Deploy\ModularShipWeapons.dll'
$version = ([xml](Get-Content -LiteralPath (Join-Path $project 'ModularShipWeapons.csproj') -Raw)).Project.PropertyGroup.FileVersion | Where-Object { $_ } | Select-Object -First 1
if (!$version) { throw 'Missing plugin file version.' }
function Show-MswPair([string]$Folder) {
    foreach ($file in 'ModularShipWeapons.dll','MSW.Core.dll') {
        $path = Join-Path $Folder $file
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { "Missing $path"; continue }
        $ver = [Diagnostics.FileVersionInfo]::GetVersionInfo($path).FileVersion
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
        "$file  version=$ver  SHA256=$hash"
        if ($ver -ne $version) { "WARNING: $file should have file version $version." }
    }
}
if (!$LogPath) {
    "Expected Steam option: -plugins:""$target"""
    foreach ($stage in 'Debug','Release','Deploy') {
        $folder = Join-Path $project "bin\$stage"
        if ($stage -eq 'Release' -and !(Test-Path -LiteralPath $folder)) { continue }
        "$stage output: $folder"
        Show-MswPair $folder
    }
    $check = Join-Path $project 'check-accuracy-build.ps1'
    if (Test-Path -LiteralPath $check) {
        try {
            & $check -BuildDirectory (Join-Path $project 'bin\Debug') -DeployDirectory (Join-Path $project 'bin\Deploy')
        } catch { "Deployment check failed: $($_.Exception.Message)" }
    }
    $sessions = @(Get-Process -Name SpaceEngineers2 -ErrorAction SilentlyContinue)
    if (!$sessions.Count) { throw 'SE2 is closed. Run this check at the main menu to inspect the active process.' }
    $root = Join-Path $env:APPDATA 'SpaceEngineers2\ModularShipWeapons'
    foreach ($game in $sessions) {
        "SE2 process $($game.Id)"
        try {
            $line = (Get-CimInstance Win32_Process -Filter "ProcessId=$($game.Id)" -ErrorAction Stop).CommandLine
            $options = [regex]::Matches($line,'(?i)-plugins:\s*"?([^"\r\n]*?ModularShipWeapons\.dll)(?="|\s|$)')
            if (!$options.Count) { 'No explicit MSW DLL path visible on this process. Check Steam Launch Options.' }
            foreach ($option in $options) {
                $requested = $option.Groups[1].Value
                "Requested plugin: $requested"
                if ($requested -ne $target) {
                    'WARNING: requested path differs from this deployment.'
                    if ([IO.Path]::IsPathRooted($requested) -and $requested -notmatch '^[\\/]{2}') {
                        Show-MswPair ([IO.Path]::GetDirectoryName($requested))
                    }
                }
            }
        } catch { 'Command line unavailable. Use the startup line below.' }
        $log = Get-ChildItem -LiteralPath $root -Filter "ModularShipWeapons_*_$($game.Id).log" -File -ErrorAction SilentlyContinue |
            Where-Object { $_.LastWriteTime -ge $game.StartTime.AddSeconds(-2) } |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($log) { & $PSCommandPath -LogPath $log.FullName } else { 'No MSW log for this process yet.' }
    }
    return
}
"Session log: $([IO.Path]::GetFileName($LogPath))"
$lines = @(Get-Content -LiteralPath $LogPath -Encoding UTF8)
$startup = $lines | Where-Object { $_ -match 'Plugin loaded\.' } | Select-Object -First 1
$startup
if ($startup -match 'MSW build=([0-9.]+) path=(.+?) module=') {
    if ($Matches[1] -ne $version) { "FAIL: expected MSW $version but loaded $($Matches[1])." }
    elseif ($Matches[2] -ieq $target) { "PASS: MSW $version started from this deployment." }
    else { "WARNING: MSW $version started from a different location." }
} elseif ($startup) { 'Legacy startup marker. Verify the deployed file versions and hashes above.' }
else { 'No plugin startup line found.' }
$lines | Where-Object { $_ -match 'functional prefabs prepared|MSW icons ready|server dispersion active|T100 barrel stored' } | Select-Object -Last 8
$shots = @($lines -match 'MSW shot grid=')
$angles = @($lines -match 'MSW cone grid=')
"Shots=$($shots.Count) tracers=$(@($shots -match 'type=Tracer').Count) angle records=$($angles.Count)"
$angles | Select-Object -Last 3
