# Modular Ship Weapons

Version 0.1.0 by Benjamin Hickey · Space Engineers 2 · C# / .NET 9

This first prototype tests loading, client world entry and cleanup. It has no keys,
weapons, simulation changes or save data. Built against Steam version 4.1.1.97.
The first in-game test is pending.

## Before you run it

This unsigned prototype runs inside the game with your Windows account's privileges.
Only run code from a source you trust. Back up valuable saves and use a new
disposable single-player world for testing. Leave existing worlds untouched.

## Build and deploy

Use Windows PowerShell in the repository root with the retail Steam game installed,
Steam signed in, .NET SDK 9 or newer and NuGet access for Lib.Harmony 2.3.6.
The verified SDK is 10.0.201. Use the CLI if your Visual Studio installation
cannot target net9.0. Keep the game closed during deployment.

`powershell
dotnet build .\ModularShipWeapons.sln -c Debug
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ModularShipWeapons\run-game.ps1 -NoLaunch
`

The official script builds again and copies the plugin, Harmony and debug symbols to
ModularShipWeapons\bin\Deploy. It discovers Steam automatically and stores the
local path in ignored Game2Dir.local.props. Game assemblies stay in place.

## Launch and test

With the game closed, run this from the repository root to deploy the last
Debug build and launch it for one session. Omit -NoBuild to rebuild first.

`powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\ModularShipWeapons\run-game.ps1 -NoBuild
`

1. Wait for the main menu. The starter can create separate bootstrap and engine logs.
   Only the engine log should contain [ModularShipWeapons] v0.1.0 initialized successfully.
2. Create a disposable single-player Creative world. Look near the upper left for
   Modular Ship Weapons v0.1.0 Loaded for about six seconds after client attachment.
   Check that it disappears without input. Loading screens may obscure it.
3. Return to the menu. Check for client detachment and exit normally.
   To test repeat entry, create another fresh world in the same run before exiting.

## Verify logs

In Windows PowerShell, check the newest plugin logs for this launch by timestamp.
The bootstrap log may only say Plugin loaded. Look for initialization once in the
engine process, Client session attached., Server session attached. in single player,
and World notification added. The last line confirms UI insertion, not visibility.

`powershell
$base = Join-Path $env:APPDATA 'SpaceEngineers2'
Get-ChildItem "$base\ModularShipWeapons\ModularShipWeapons*.log" |
    Sort-Object LastWriteTime -Descending | Select-Object -First 2 |
    ForEach-Object { $_.FullName; Get-Content -LiteralPath $_.FullName }
Get-ChildItem "$base\Temp\Logs" -File -Filter *.log |
    Sort-Object LastWriteTime -Descending | Select-Object -First 10 |
    Select-String -SimpleMatch 'ModularShipWeapons'
`

The second command checks game loader diagnostics. If initialization is missing,
check for load errors, feature OFF or install failures. Verify both DLLs are in
bin\Deploy and rebuild after game updates. If only the notice is missing, check
the plugin log for overlay availability or UI errors.

## Disable or remove

Exit the game fully and start normally from Steam. The script does not persist
launch options. If you manually added a -plugins argument in Steam Properties,
remove only this plugin's argument. For local removal, delete the generated
ModularShipWeapons\bin\Deploy folder while the game is closed. Rebuilding and
deploying restores it. No game files or saves need to be changed.

## Design

Keen's PrototypeEngineers starter queues an engine-thread check once per second.
The first guarded engine callback logs success. Client session changes trigger
a non-interactive Avalonia overlay on the UI thread. No game methods are patched.
Disposal stops polling and requests UI cleanup. Keep the vendored SE2Core untouched.

## Milestone 1 resolver tests

Use the .NET 8 runtime for tests alongside the plugin SDK. From the root run

`powershell
dotnet build .\ModularShipWeapons.sln
dotnet test .\ModularShipWeapons.sln --no-build
`

MSW.Tests references only MSW.Core. The synthetic G01 fixture expects one head,
one primary, one branch, one loader, one magazine and one cooler with five edges.
The game plugin still runs only its original lifecycle and notification.
See [resolver design and evidence](docs/MSW-Milestone1.md).
