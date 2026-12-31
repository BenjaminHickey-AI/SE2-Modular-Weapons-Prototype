# Windows PowerShell 5.1. Read PE metadata without loading game dependencies.
param([Parameter(Mandatory=$true)][string]$BuildDirectory, [string]$DeployDirectory)
$ErrorActionPreference = 'Stop'
$required = '0.1.5.6'
foreach ($name in 'MSW.Core.dll','ModularShipWeapons.dll') {
    $built = Join-Path $BuildDirectory $name
    if (!(Test-Path -LiteralPath $built -PathType Leaf)) { throw "Missing $built. Rebuild without -NoBuild." }
    $version = [System.Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path -LiteralPath $built).Path).FileVersion
    if ($version -ne $required) { throw "MSW 3C.2B requires $name file version $required. Found $version at $built. Rebuild without -NoBuild." }
    if ($DeployDirectory) {
        $copy = Join-Path $DeployDirectory $name
        $digest = (Get-FileHash -LiteralPath $built -Algorithm SHA256).Hash
        if ((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash -ne $digest) { throw "Stale or mismatched deployment at $copy" }
        Write-Host "Verified MSW 3C.2B $name $version SHA256 $digest"
    }
}
