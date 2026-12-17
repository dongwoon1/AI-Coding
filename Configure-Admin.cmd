@echo off
cd /d "%~dp0"
echo Configure the local demo01 administrator for employee E01.
echo Existing sessions for this account will be invalidated.
choice /M "Continue"
if errorlevel 2 exit /b
dotnet run --project Back --no-launch-profile -- provision demo01 E01 admin
pause
