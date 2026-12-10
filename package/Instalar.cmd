@echo off
rem Instala ou atualiza o Meet Touch. Pede permissao de administrador.
setlocal
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath $env:ComSpec -ArgumentList '/c \"\"%~f0\"\"' -Verb RunAs"
    exit /b
)

echo === Meet Touch: verificando o notebook ===
echo.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\check-notebook.ps1"
echo.
echo Feche o Zoom e o Teams antes de continuar.
choice /c SN /m "Continuar com a instalacao"
if errorlevel 2 exit /b

echo.
echo === Meet Touch: instalando ===
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bridge\install.ps1"
echo.
pause
