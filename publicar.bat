@echo off
rem Gera o PURGEX pronto para levar a outro PC (nao precisa instalar o .NET la).
rem Saida: ..\PurgeX-dist\PurgeX.exe + LEIA-ME.txt
rem Sempre recompila do zero a partir do codigo atual desta pasta.
rem Para Windows de 32 bits: publicar.bat x86
cd /d "%~dp0"
echo Fechando o PurgeX se estiver aberto ...
taskkill /f /im PurgeX.exe >nul 2>&1
echo Gerando PurgeX.exe a partir do codigo atual ...
rmdir /s /q obj\Release >nul 2>&1
if /i "%~1"=="x86" (set RID=win-x86) else (set RID=win-x64)
dotnet publish -c Release -r %RID% --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "..\PurgeX-dist" -nologo -v q
if errorlevel 1 (
    echo.
    echo FALHOU. Veja os erros acima. O .exe antigo NAO foi atualizado.
    pause
    exit /b 1
)
copy /y "LEIA-ME.txt" "..\PurgeX-dist\LEIA-ME.txt" >nul
copy /y "instalar.bat" "..\PurgeX-dist\instalar.bat" >nul
copy /y "instalar.ps1" "..\PurgeX-dist\instalar.ps1" >nul
copy /y "desinstalar.bat" "..\PurgeX-dist\desinstalar.bat" >nul
copy /y "desinstalar.ps1" "..\PurgeX-dist\desinstalar.ps1" >nul
echo.
echo Pronto: %~dp0..\PurgeX-dist
echo Para instalar no PC: rode instalar.bat dentro dessa pasta.
for %%F in ("..\PurgeX-dist\PurgeX.exe") do echo Arquivo gerado em %%~tF (confira se e de agora^)
pause
