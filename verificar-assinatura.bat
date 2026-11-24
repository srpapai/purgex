@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

REM Confere a assinatura digital e mostra o SHA-256 de um executavel baixado/gerado.
REM Uso: verificar-assinatura.bat [caminho\PurgeX.exe]
set "EXE=%~1"
if "%EXE%"=="" (
    for %%f in ("..\PurgeX-dist\PurgeX.exe" "dist\PurgeX.exe" "bin\Release\net8.0-windows\PurgeX.exe") do (
        if not defined EXE if exist "%%~f" set "EXE=%%~f"
    )
)
if "%EXE%"=="" (
    echo ERRO: informe o caminho do executavel ou rode publicar.bat primeiro.
    exit /b 1
)
if not exist "%EXE%" (
    echo ERRO: arquivo nao encontrado: %EXE%
    exit /b 1
)

set "SIGNTOOL="
for /f "delims=" %%i in ('where signtool 2^>nul') do if not defined SIGNTOOL set "SIGNTOOL=%%i"
if not defined SIGNTOOL (
    for /d %%d in ("C:\Program Files (x86)\Windows Kits\10\bin\*" "C:\Program Files\Windows Kits\10\bin\*") do (
        if exist "%%~d\x64\signtool.exe" set "SIGNTOOL=%%~d\x64\signtool.exe"
    )
)

echo Arquivo: %EXE%
if defined SIGNTOOL (
    "%SIGNTOOL%" verify /pa "%EXE%"
    if errorlevel 1 (echo Assinatura: INVALIDA ou ausente) else (echo Assinatura: VALIDA)
) else (
    echo SignTool nao encontrado: nao foi possivel verificar a assinatura.
)
powershell -NoProfile -Command "(Get-FileHash -LiteralPath '%EXE%' -Algorithm SHA256).Hash.ToLower()"
endlocal
