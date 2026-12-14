@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start.ps1" %*
if errorlevel 1 (
    echo Failed to build or start TibiaScape-Bot. Close the running bot before rebuilding.
    pause
    exit /b 1
)
