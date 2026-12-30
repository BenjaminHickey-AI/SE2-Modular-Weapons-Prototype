@echo off
echo MSW disposable Creative test. SE2 must be closed.
echo Adds the nine project test flags and cone diagnostics in this copy only.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0ModularShipWeapons\run-game.ps1" -NoLaunch -TraceCone -RetestProfile
if errorlevel 1 echo BUILD OR DEPLOY FAILED. Do not test an older DLL.
pause
