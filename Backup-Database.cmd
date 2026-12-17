@echo off
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Database\backup.ps1"
if errorlevel 1 (
 echo Backup failed. Check that the local database is running.
 pause
 exit /b 1
)
echo Local backup complete. Do not upload the archive.
pause
