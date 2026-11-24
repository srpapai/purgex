param(
    [string]$InstallDir = "",
    [switch]$NoDesktop,
    [switch]$NoStartMenu,
    [switch]$NoRegistry,
    [switch]$RemoveData,
    [switch]$Force
)

# Remove arquivos, atalhos e o registro de desinstalacao. Por padrao MANTEM %AppData%\PurgeX.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSCommandPath
$customInstallDir = -not [string]::IsNullOrWhiteSpace($InstallDir)
if (-not $customInstallDir) { $InstallDir = Join-Path $env:ProgramFiles "PurgeX" }

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$admin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ((-not $NoRegistry -or -not $NoStartMenu -or -not $NoDesktop -or -not $customInstallDir) -and -not $admin) {
    throw "Execute desinstalar.bat (ele pede administrador)."
}

if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
    if (-not $Force) { throw "O PURGEX esta aberto. Feche-o ou rode com -Force." }
    Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Verb RunAs -Wait
    Start-Sleep -Milliseconds 600
}

if (Test-Path $InstallDir) { Remove-Item $InstallDir -Recurse -Force; Write-Host "Removido: $InstallDir" }

if (-not $NoStartMenu) {
    $menu = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\PurgeX"
    if (Test-Path $menu) { Remove-Item $menu -Recurse -Force; Write-Host "Removido: $menu" }
}
if (-not $NoDesktop) {
    $link = Join-Path ([Environment]::GetFolderPath("DesktopDirectory")) "PURGEX.lnk"
    if (Test-Path $link) { Remove-Item $link -Force; Write-Host "Removido: $link" }
}
if (-not $NoRegistry) {
    $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PurgeX"
    if (Test-Path $key) { Remove-Item $key -Recurse -Force; Write-Host "Registro de desinstalacao removido." }
}
if ($RemoveData) {
    $data = Join-Path $env:APPDATA "PurgeX"
    if (Test-Path $data) { Remove-Item $data -Recurse -Force; Write-Host "Removido (dados): $data" }
} else {
    Write-Host "Configuracoes e historico foram mantidos em %AppData%\PurgeX."
}
Write-Host "PURGEX desinstalado."
