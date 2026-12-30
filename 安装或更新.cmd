@echo off
setlocal
rem Let Windows PowerShell find its own modules when called from PowerShell 7.
set "PSModulePath="
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0install.ps1" -AutoStartT3
if errorlevel 1 goto fail
pause
exit /b 0
:fail
pause
exit /b 1
