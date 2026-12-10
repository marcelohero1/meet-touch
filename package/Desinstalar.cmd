@echo off
rem Remove o Meet Touch e devolve o touchpad para a Dell. Pede permissao de administrador.
setlocal
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath $env:ComSpec -ArgumentList '/c \"\"%~f0\"\"' -Verb RunAs"
    exit /b
)

choice /c SN /m "Remover o Meet Touch deste notebook"
if errorlevel 2 exit /b
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bridge\uninstall.ps1"
echo.
echo Remova tambem a extensao Meet Touch Controls em chrome://extensions.
echo.
pause
