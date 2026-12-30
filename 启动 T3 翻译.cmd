@echo off
setlocal
set "LINGUABRIDGE_HOME=%LOCALAPPDATA%\LinguaBridge"
set "BRIDGE=%LINGUABRIDGE_HOME%\bin\LinguaBridge.exe"
if exist "%BRIDGE%" goto run
set "PSModulePath="
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0install.ps1"
if errorlevel 1 goto fail
:run
"%BRIDGE%" bridge t3 launch
if errorlevel 1 goto fail
exit /b 0
:fail
pause
exit /b 1
