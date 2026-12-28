@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -File "%~dp0Publish.ps1"
pause
