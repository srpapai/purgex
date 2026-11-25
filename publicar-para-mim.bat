@echo off
setlocal EnableDelayedExpansion
cd /d "%~dp0"

echo ==================================================
echo  PURGEX - publicar SOMENTE para uso pessoal
echo ==================================================
echo.
echo Nada e enviado para a internet. Nao usa git, nao cria release, nao sobe arquivo algum.
echo O unico efeito e gerar arquivos na pasta ao lado desta.
echo.

where dotnet >nul 2>&1
if errorlevel 1 (
    echo ERRO: o dotnet nao esta no PATH. Instale o .NET 8 SDK ou rode isto no "Developer Command Prompt".
    exit /b 1
)

set "VER="
for /f "tokens=3 delims=<>" %%v in ('findstr /i /c:"<Version>" PurgeX.csproj') do set "VER=%%v"
if not defined VER (
    echo ERRO: nao consegui ler a versao em PurgeX.csproj.
    exit /b 1
)
if /i "%~1"=="x86" (set "RID=win-x86") else (set "RID=win-x64")
set "OUT=%~dp0..\PurgeX-para-mim\PurgeX-v%VER%"

echo Fechando o PURGEX se estiver aberto ...
taskkill /f /im PurgeX.exe >nul 2>&1
if exist "%OUT%" rmdir /s /q "%OUT%" >nul 2>&1

echo Gerando PurgeX.exe (%RID%, .NET embutido) ...
rem Sem compressao: o bundle fica maior em disco, mas nao descomprime assemblies na abertura.
rem Medido neste PC: ~232 MB de working set e ~1,06 s ate a janela (com compressao: ~333 MB e ~1,34 s).
dotnet publish PurgeX.csproj -c Release -r %RID% --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=false -p:DebugType=None -o "%OUT%" -nologo
if errorlevel 1 (
    echo.
    echo FALHOU. Nenhum arquivo publicado.
    exit /b 1
)

echo Assinando PurgeX.exe com certificado local CN=Srpapai ...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0assinar-para-mim.ps1" -Exe "%OUT%\PurgeX.exe"
if errorlevel 1 (
    echo.
    echo FALHOU na assinatura. Nenhum arquivo publicado.
    exit /b 1
)

copy /y LEIA-ME.txt "%OUT%\LEIA-ME.txt" >nul
copy /y LICENSE "%OUT%\LICENSE" >nul
copy /y instalar.bat "%OUT%\instalar.bat" >nul
copy /y instalar.ps1 "%OUT%\instalar.ps1" >nul
copy /y desinstalar.bat "%OUT%\desinstalar.bat" >nul
copy /y desinstalar.ps1 "%OUT%\desinstalar.ps1" >nul
set "FEED=%~2"
if not defined FEED (
    > "%OUT%\sem-update.txt" echo Build privado: a verificacao de atualizacao fica desativada.
) else (
    > "%OUT%\update-feed.txt" echo %FEED%
)
powershell -NoProfile -Command "(Get-FileHash -LiteralPath '%OUT%\PurgeX.exe' -Algorithm SHA256).Hash.ToLower() + '  PurgeX.exe' | Out-File -Encoding ascii '%OUT%\SHA256.txt'"

echo.
echo Pronto: %OUT%
echo.
echo Como usar:
echo   Portatil: dando dois cliques em "%OUT%\PurgeX.exe"
echo   Instalado: rodando "%OUT%\instalar.bat" (pede administrador)
echo.
if defined FEED (
    echo Canal de atualizacao deste build: %FEED%
    echo Para mudar o canal, use a pagina Atualizacoes dentro do app.
) else (
    echo Este build NAO consulta o GitHub ao clicar em "VERIFICAR ATUALIZACAO".
    echo O arquivo sem-update.txt ao lado do .exe e que desativa essa consulta.
    echo Dica: publicar-para-mim.bat x86 https://github.com/SEU-USUARIO/SEU-REPO/releases/latest
)
pause
