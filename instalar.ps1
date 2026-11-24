param(
    [string]$Exe = "",
    [string]$InstallDir = "",
    [switch]$NoDesktop,
    [switch]$NoStartMenu,
    [switch]$NoRegistry,
    [switch]$Force
)

# Instala o PURGEX a partir do .exe publicado. Nunca apaga %AppData%\PurgeX (backups e historico).
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSCommandPath
$customInstallDir = -not [string]::IsNullOrWhiteSpace($InstallDir)
if (-not $customInstallDir) { $InstallDir = Join-Path $env:ProgramFiles "PurgeX" }

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ((-not $NoRegistry -or -not $NoStartMenu -or -not $NoDesktop -or -not $customInstallDir) -and -not $admin) {
    throw "Execute instalar.bat (ele pede administrador) para instalar no Program Files."
}

if ([string]::IsNullOrWhiteSpace($Exe)) {
    foreach ($candidate in @(
        (Join-Path $root "PurgeX.exe"),
        (Join-Path $root "..\PurgeX-dist\PurgeX.exe"),
        (Join-Path $root "dist\PurgeX.exe"),
        (Join-Path $root "bin\Release\net8.0-windows\PurgeX.exe"),
        (Join-Path $root "bin\Debug\net8.0-windows\PurgeX.exe")
    )) { if (Test-Path $candidate) { $Exe = $candidate; break } }
}
if ([string]::IsNullOrWhiteSpace($Exe) -or -not (Test-Path $Exe)) {
    throw "Executavel nao encontrado. Rode publicar.bat ou informe -Exe."
}
$Exe = (Resolve-Path $Exe).Path
$targetExe = Join-Path $InstallDir "PurgeX.exe"

if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
    if (-not $Force) { throw "O PURGEX esta aberto. Feche-o ou rode com -Force." }
    Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Verb RunAs -Wait
    Start-Sleep -Milliseconds 600
}

New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
Copy-Item $Exe $targetExe -Force
# O marcador de atualizacao (sem-update.txt / update-feed.txt) viaja junto com o .exe publicado.
foreach ($extra in @("LEIA-ME.txt", "LICENSE", "sem-update.txt", "update-feed.txt")) {
    $sourceExtra = Join-Path (Split-Path -Parent $Exe) $extra
    if (Test-Path $sourceExtra) { Copy-Item $sourceExtra (Join-Path $InstallDir $extra) -Force }
}
Write-Host "Arquivos copiados para: $InstallDir"

if (-not $NoStartMenu) {
    $menu = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\PurgeX"
    New-Item -ItemType Directory -Path $menu -Force | Out-Null
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut((Join-Path $menu "PURGEX.lnk"))
    $link.TargetPath = $targetExe
    $link.WorkingDirectory = $InstallDir
    $link.IconLocation = "$targetExe,0"
    $link.Description = "PURGEX - diagnostico e otimizacao de hardware"
    $link.Save()
    $un = $shell.CreateShortcut((Join-Path $menu "Desinstalar PURGEX.lnk"))
    $un.TargetPath = "powershell.exe"
    $un.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $root 'desinstalar.ps1')`""
    $un.WorkingDirectory = $root
    $un.Description = "Remover o PURGEX deste computador"
    $un.Save()
    Write-Host "Atalhos do menu Iniciar criados."
}

if (-not $NoDesktop) {
    $desktop = [Environment]::GetFolderPath("DesktopDirectory")
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut((Join-Path $desktop "PURGEX.lnk"))
    $link.TargetPath = $targetExe
    $link.WorkingDirectory = $InstallDir
    $link.IconLocation = "$targetExe,0"
    $link.Description = "PURGEX"
    $link.Save()
    Write-Host "Atalho da area de trabalho criado."
}

if (-not $NoRegistry) {
    $version = (Get-Item $targetExe).VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($version)) { $version = "0.0.0" }
    $sizeKb = [int]((Get-ChildItem $InstallDir -Recurse -File | Measure-Object -Sum Length).Sum / 1KB)
    $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PurgeX"
    New-Item -Path $key -Force | Out-Null
    Set-ItemProperty $key DisplayName "PURGEX"
    Set-ItemProperty $key DisplayVersion $version
    Set-ItemProperty $key Publisher "PURGEX"
    Set-ItemProperty $key InstallLocation $InstallDir
    Set-ItemProperty $key DisplayIcon $targetExe
    Set-ItemProperty $key UninstallString "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$(Join-Path $root 'desinstalar.ps1')`""
    Set-ItemProperty $key EstimatedSize $sizeKb
    Set-ItemProperty $key NoModify 1
    Set-ItemProperty $key NoRepair 1
    Write-Host "Registro de desinstalacao criado (v$version)."
}

Write-Host "Pronto. Configuracoes e historico permanecem em %AppData%\PurgeX."
