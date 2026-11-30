param(
    [string]$InstallDir = "",
    [switch]$NoDesktop,
    [switch]$NoStartMenu,
    [switch]$NoRegistry,
    [switch]$RemoveData,
    [switch]$Force,
    [switch]$Quiet
)

# Remove o PURGEX. Por padrao MANTEM %AppData%\PurgeX.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSCommandPath
$logPath = Join-Path $env:TEMP "purgex-uninstall.log"
$transcriptStarted = $false
try { Start-Transcript -Path $logPath -Append -ErrorAction SilentlyContinue | Out-Null; $transcriptStarted = $true } catch {}

function Write-Ui([string]$Text, [ConsoleColor]$Color = [ConsoleColor]::Gray) { if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color } }
function Write-Ok([string]$Text) { Write-Ui $Text ([ConsoleColor]::Green) }
function Write-WarnUi([string]$Text) { Write-Ui $Text ([ConsoleColor]::Yellow) }
function Fail([string]$Text) { Write-Ui "ERRO: $Text" ([ConsoleColor]::Red); throw $Text }

try {
    $customInstallDir = -not [string]::IsNullOrWhiteSpace($InstallDir)
    if (-not $customInstallDir) { $InstallDir = Join-Path $env:ProgramFiles "PurgeX" }

    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $admin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if ((-not $NoRegistry -or -not $NoStartMenu -or -not $NoDesktop -or -not $customInstallDir) -and -not $admin) {
        Fail "Execute desinstalar.bat como administrador."
    }

    if (-not $Quiet) {
        Write-Host ""
        Write-Host "  PURGEX - Desinstalador" -ForegroundColor White
        Write-Host "  ----------------------------------------" -ForegroundColor DarkGray
        Write-Ui "  Pasta: $InstallDir"
        Write-Host ""
    }

    if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
        if (-not $Force -and $Quiet) { Fail "O PURGEX esta aberto. Feche-o ou rode com -Force." }
        Write-WarnUi "  Fechando PurgeX..."
        try { Get-Process PurgeX -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800 } catch {}
        if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
            Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Wait -WindowStyle Hidden
            Start-Sleep -Milliseconds 600
            if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
                Fail "O PURGEX ainda esta aberto. Feche o app e tente de novo."
            }
        }
    }

    if (-not $Quiet -and -not $RemoveData) {
        $ans = Read-Host "  Remover tambem configuracoes e historico em %AppData%\PurgeX? (S/N)"
        if ($ans -match '^(s|sim|y|yes)$') { $RemoveData = $true }
    }

    # If running from inside InstallDir, copy self to temp and re-run
    $self = $PSCommandPath
    $inInstallDir = $self -and (Test-Path $InstallDir) -and ($self.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase))
    if ($inInstallDir -and -not $env:PURGEX_UNINSTALL_REEXEC) {
        $tmp = Join-Path $env:TEMP ("purgex-uninstall-" + [Guid]::NewGuid().ToString('N') + ".ps1")
        Copy-Item $self $tmp -Force
        # Cotar os caminhos: Start-Process junta os itens com espacos e um caminho com espaco chegaria fatiado ao filho.
        $childArgs = @("-NoProfile","-ExecutionPolicy","Bypass","-File", ('"' + $tmp + '"'), "-InstallDir", ('"' + $InstallDir + '"'))
        if ($NoDesktop) { $childArgs += "-NoDesktop" }
        if ($NoStartMenu) { $childArgs += "-NoStartMenu" }
        if ($NoRegistry) { $childArgs += "-NoRegistry" }
        if ($RemoveData) { $childArgs += "-RemoveData" }
        if ($Force) { $childArgs += "-Force" }
        if ($Quiet) { $childArgs += "-Quiet" }
        $env:PURGEX_UNINSTALL_REEXEC = "1"
        $p = Start-Process -FilePath "powershell.exe" -ArgumentList $childArgs -Wait -PassThru
        if ($transcriptStarted) { try { Stop-Transcript | Out-Null } catch {} }
        exit $p.ExitCode
    }

    if (Test-Path -LiteralPath $InstallDir) {
        $resolvedInstall = (Resolve-Path -LiteralPath $InstallDir).ProviderPath.TrimEnd('\')
        $driveRoot = [IO.Path]::GetPathRoot($resolvedInstall).TrimEnd('\')
        $programFiles = $env:ProgramFiles.TrimEnd('\')
        if ((Split-Path -Leaf $resolvedInstall) -ine 'PurgeX' -or $resolvedInstall -ieq $driveRoot -or $resolvedInstall -ieq $programFiles) {
            Fail "Caminho de instalacao invalido: $resolvedInstall. Remocao abortada por seguranca."
        }
        Remove-Item $InstallDir -Recurse -Force -ErrorAction SilentlyContinue
        if (Test-Path $InstallDir) {
            # last resort: schedule cleanup
            $cmd = "cmd.exe /c ping 127.0.0.1 -n 3 > nul & rmdir /s /q `"$InstallDir`""
            Start-Process -FilePath "cmd.exe" -ArgumentList "/c", $cmd -WindowStyle Hidden
            Write-WarnUi "  [!] Alguns arquivos serao removidos em instantes."
            Start-Sleep -Seconds 5
        } else {
            Write-Ok "  [OK] Removido: $InstallDir"
        }
        if (Test-Path $InstallDir) {
            Fail "Nao foi possivel remover a pasta de instalacao. Feche o PURGEX e tente de novo."
        }
    }

    if (-not $NoStartMenu) {
        $menu = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\PurgeX"
        if (Test-Path $menu) { Remove-Item $menu -Recurse -Force -ErrorAction SilentlyContinue; Write-Ok "  [OK] Atalhos do Menu Iniciar removidos." }
    }
    if (-not $NoDesktop) {
        $desktop = [Environment]::GetFolderPath("DesktopDirectory")
        $link = Join-Path $desktop "PURGEX.lnk"
        if (Test-Path $link) { Remove-Item $link -Force -ErrorAction SilentlyContinue; Write-Ok "  [OK] Atalho da area de trabalho removido." }
        $publicDesktop = Join-Path $env:Public "Desktop\PURGEX.lnk"
        if (Test-Path $publicDesktop) { Remove-Item $publicDesktop -Force -ErrorAction SilentlyContinue }
    }
    if (-not $NoRegistry) {
        $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PurgeX"
        if (Test-Path $key) { Remove-Item $key -Recurse -Force -ErrorAction SilentlyContinue; Write-Ok "  [OK] Registro de desinstalacao removido." }
    }
    if ($RemoveData) {
        $data = Join-Path $env:APPDATA "PurgeX"
        if (Test-Path $data) { Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue; Write-Ok "  [OK] Dados removidos: $data" }
    } else {
        Write-Ui "  Configuracoes e historico mantidos em %AppData%\PurgeX." ([ConsoleColor]::DarkGray)
    }

    Write-Host ""
    Write-Ok "  PURGEX desinstalado."
    Write-Ui "  Log: $logPath"
    Write-Host ""
} finally {
    if ($transcriptStarted) { try { Stop-Transcript | Out-Null } catch {} }
}