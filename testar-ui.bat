@echo off
rem Teste de regressao de UI: abre as paginas principais e salva um PNG de cada uma em ui-tests\.
rem Precisa de administrador (o PURGEX exige elevacao); este bat se eleva sozinho.
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0testar-ui.ps1" %*
pause
