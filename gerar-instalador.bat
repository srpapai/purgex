@echo off
setlocal
cd /d "%~dp0"
for /f "usebackq tokens=3 delims=<>" %%v in (`findstr /r /c:"<Version>.*</Version>" PurgeX.csproj`) do set VERSION=%%v
if "%VERSION%"=="" set VERSION=0.0.0
set "PKG=..\PurgeX-para-mim\PurgeX-v%VERSION%"
if not exist "%PKG%\PurgeX.exe" (
  echo Pacote nao encontrado: %PKG%
  echo Rode publicar-para-mim.bat primeiro.
  exit /b 1
)
set "ISCC="
if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if exist "C:\Program Files\Inno Setup 6\ISCC.exe" set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if "%ISCC%"=="" (
  echo Inno Setup 6 nao encontrado. Instale: winget install JRSoftware.InnoSetup
  echo O script instalador.iss esta pronto em: %~dp0instalador.iss
  exit /b 1
)
"%ISCC%" "/DAppVersion=%VERSION%" "/DSourcePkg=%PKG%" "instalador.iss"
if errorlevel 1 exit /b 1
set "SETUP=..\PurgeX-para-mim\PURGEX-Setup-%VERSION%.exe"
if not exist "%SETUP%" (
  echo ERRO: instalador nao encontrado: %SETUP%
  exit /b 1
)
echo Assinando o instalador com certificado local CN=Srpapai ...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0assinar-para-mim.ps1" -Exe "%SETUP%"
if errorlevel 1 (
  echo.
  echo FALHOU na assinatura do instalador.
  exit /b 1
)
echo Instalador gerado e assinado em %SETUP%
