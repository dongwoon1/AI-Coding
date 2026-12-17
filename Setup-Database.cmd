@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Database\setup.ps1"
if errorlevel 1 (
 echo Database setup failed.
 pause
 exit /b 1
)
echo Database ready on 127.0.0.1:55432 / company_portal
pause
