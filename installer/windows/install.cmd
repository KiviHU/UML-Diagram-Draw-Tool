@echo off
rem Starts the installer with a double click; no need to change the PowerShell execution policy.
rem Switches: install.cmd -Desktop (desktop shortcut) | install.cmd -Uninstall | install.cmd -Uninstall -Purge
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
if errorlevel 1 (
    echo.
    echo Installation failed.
)
pause
