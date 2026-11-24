@echo off
rem Teste de integracao por UIAutomation: clica de verdade no PURGEX e confere as paginas.
rem Precisa de administrador (o PURGEX exige elevacao); este bat se eleva sozinho.
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 (
    powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
    exit /b
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0testar-uia.ps1" %*
pause
