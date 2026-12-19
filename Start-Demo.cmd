@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Start-Portal.ps1" -Demo
if errorlevel 1 (
 echo Portal startup failed. Check the message above.
 pause
 exit /b 1
)
