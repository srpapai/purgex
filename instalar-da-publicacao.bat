@echo off
setlocal
rem Copia a publicacao do PurgeX para Program Files sem arquivos .pdb.
cd /d "%~dp0"
set "SRC=bin\Release\net8.0-windows10.0.17763\win-x64\publish"
set "DST=C:\Program Files\PurgeX"
if not exist "%SRC%\PurgeX.exe" (
  echo Publicacao nao encontrada em "%SRC%".
  echo Rode antes: dotnet publish PurgeX.csproj -c Release -r win-x64 --self-contained true
  exit /b 1
)
net session >nul 2>&1
if errorlevel 1 (
  echo Solicitando permissao de administrador...
  powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -Verb RunAs"
  exit /b
)
robocopy "%SRC%" "%DST%" /E /R:1 /W:1 /XF *.pdb /NFL /NDL /NP
if errorlevel 8 (
  echo Falha ao copiar para "%DST%".
  exit /b 1
)
echo Instalacao concluida (sem .pdb): %DST%
exit /b 0
