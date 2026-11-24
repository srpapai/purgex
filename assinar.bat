@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

REM Assina todos os executaveis publicados do PURGEX e verifica cada assinatura.
REM Duas formas de usar (uma delas e suficiente):
REM   set PURGEX_CERT_THUMBPRINT=XXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX  (certificado na loja do Windows)
REM   set PURGEX_CERT_PFX=C:\caminho\cert.pfx   +   set PURGEX_CERT_PASSWORD=senha
REM Veja o README.md (secao "Assinatura do aplicativo").

if "%PURGEX_CERT_THUMBPRINT%"=="" if "%PURGEX_CERT_PFX%"=="" (
    echo ERRO: defina PURGEX_CERT_THUMBPRINT ou PURGEX_CERT_PFX ^+ PURGEX_CERT_PASSWORD.
    exit /b 1
)
if defined PURGEX_CERT_PFX (
    if not exist "%PURGEX_CERT_PFX%" (
        echo ERRO: arquivo PFX nao encontrado: %PURGEX_CERT_PFX%
        exit /b 1
    )
    if "%PURGEX_CERT_PASSWORD%"=="" (
        echo ERRO: defina PURGEX_CERT_PASSWORD para usar o PFX.
        exit /b 1
    )
)

set "SIGNTOOL="
for /f "delims=" %%i in ('where signtool 2^>nul') do if not defined SIGNTOOL set "SIGNTOOL=%%i"
if not defined SIGNTOOL (
    for /d %%d in ("C:\Program Files (x86)\Windows Kits\10\bin\*" "C:\Program Files\Windows Kits\10\bin\*") do (
        if exist "%%~d\x64\signtool.exe" set "SIGNTOOL=%%~d\x64\signtool.exe"
    )
)
if not defined SIGNTOOL (
    echo ERRO: signtool.exe nao encontrado. Instale o Windows SDK ^(ou coloque signtool no PATH^).
    exit /b 1
)
echo SignTool: %SIGNTOOL%

REM Cobrem tanto a pasta do publicar.bat quanto a do GitHub Actions e o build normal.
set "TARGETS="
for %%f in (
    "..\PurgeX-dist\PurgeX.exe"
    "..\PurgeX-dist\PurgeX-x86.exe"
    "dist\PurgeX.exe"
    "dist32\PurgeX-x86.exe"
    "bin\Release\net8.0-windows\PurgeX.exe"
) do if exist "%%~f" set "TARGETS=!TARGETS! "%%~f""
REM Pacotes locais gerados por publicar-para-mim.bat (PurgeX-v*).
for /d %%d in ("..\PurgeX-para-mim\PurgeX-v*") do (
    if exist "%%~d\PurgeX.exe" set "TARGETS=!TARGETS! "%%~d\PurgeX.exe""
)
if not defined TARGETS (
    echo ERRO: nenhum executavel publicado encontrado. Rode publicar.bat antes de assinar.
    exit /b 1
)

for %%f in (!TARGETS!) do (
    echo.
    echo Assinando: %%~f
    if defined PURGEX_CERT_PFX (
        "%SIGNTOOL%" sign /f "%PURGEX_CERT_PFX%" /p "%PURGEX_CERT_PASSWORD%" /tr http://timestamp.digicert.com /td sha256 /fd sha256 "%%~f"
    ) else (
        "%SIGNTOOL%" sign /sha1 %PURGEX_CERT_THUMBPRINT% /tr http://timestamp.digicert.com /td sha256 /fd sha256 "%%~f"
    )
    if errorlevel 1 (
        echo FALHA ao assinar %%~f
        exit /b 1
    )
    "%SIGNTOOL%" verify /pa "%%~f"
    if errorlevel 1 (
        echo FALHA na verificacao de %%~f
        exit /b 1
    )
    REM O hash muda ao assinar: atualiza o SHA256.txt que acompanha o pacote.
    powershell -NoProfile -Command "(Get-FileHash -LiteralPath '%%~f' -Algorithm SHA256).Hash.ToLower() + '  %%~nxf' | Out-File -Encoding ascii '%%~dpfSHA256.txt'"
)

echo.
echo Sucesso: todos os executaveis encontrados estao assinados e verificados.
endlocal
