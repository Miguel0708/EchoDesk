@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0instalacion\Instalar.ps1"
if errorlevel 1 echo La instalacion no se completo. Lee el mensaje de arriba.
echo.
pause
