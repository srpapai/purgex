param(
    [string]$Exe = "",
    [string]$InstallDir = "",
    [switch]$NoDesktop,
    [switch]$NoStartMenu,
    [switch]$NoRegistry,
    [switch]$Force,
    [switch]$Quiet,
    [switch]$NoLaunch
)

# Instalador do PURGEX. Nunca apaga %AppData%\PurgeX.
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSCommandPath
$logPath = Join-Path $env:TEMP "purgex-install.log"
$transcriptStarted = $false
try { Start-Transcript -Path $logPath -Append -ErrorAction SilentlyContinue | Out-Null; $transcriptStarted = $true } catch {}

function Write-Ui([string]$Text, [ConsoleColor]$Color = [ConsoleColor]::Gray) {
    if (-not $Quiet) { Write-Host $Text -ForegroundColor $Color }
}
function Write-Ok([string]$Text) { Write-Ui $Text ([ConsoleColor]::Green) }
function Write-WarnUi([string]$Text) { Write-Ui $Text ([ConsoleColor]::Yellow) }
function Write-ErrUi([string]$Text) { Write-Ui $Text ([ConsoleColor]::Red) }
function Fail([string]$Text) { Write-ErrUi "ERRO: $Text"; throw $Text }

try {
    $customInstallDir = -not [string]::IsNullOrWhiteSpace($InstallDir)
    if (-not $customInstallDir) { $InstallDir = Join-Path $env:ProgramFiles "PurgeX" }

    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    $admin = (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if ((-not $NoRegistry -or -not $NoStartMenu -or -not $NoDesktop -or -not $customInstallDir) -and -not $admin) {
        Fail "Execute instalar.bat como administrador para instalar no Program Files."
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
        Fail "Executavel nao encontrado. Rode publicar.bat ou informe -Exe."
    }
    $Exe = (Resolve-Path $Exe).Path
    $sourceDir = Split-Path -Parent $Exe
    $targetExe = Join-Path $InstallDir "PurgeX.exe"

    $version = (Get-Item $Exe).VersionInfo.ProductVersion
    if ([string]::IsNullOrWhiteSpace($version)) { $version = "0.0.0" }
    $installedVersion = $null
    if (Test-Path $targetExe) {
        try { $installedVersion = (Get-Item $targetExe).VersionInfo.ProductVersion } catch {}
    }

    if (-not $Quiet) {
        Write-Host ""
        Write-Host "  PURGEX - Instalador" -ForegroundColor White
        Write-Host "  ----------------------------------------" -ForegroundColor DarkGray
        Write-Ui "  Versao do pacote: v$version"
        if ($installedVersion) { Write-Ui "  Versao instalada: v$installedVersion" }
        Write-Ui "  Destino: $InstallDir"
        Write-Ui "  Origem:  $Exe"
        Write-Host ""
    }

    # Bloqueio de downgrade: so permite versao igual ou superior, a menos que -Force.
    if ($installedVersion -and -not $Force) {
        $pkgVer = $null
        $insVer = $null
        if ([version]::TryParse($version, [ref]$pkgVer) -and [version]::TryParse($installedVersion, [ref]$insVer)) {
            $pkgNorm = [version]::new($pkgVer.Major, $pkgVer.Minor, [Math]::Max($pkgVer.Build, 0), [Math]::Max($pkgVer.Revision, 0))
            $insNorm = [version]::new($insVer.Major, $insVer.Minor, [Math]::Max($insVer.Build, 0), [Math]::Max($insVer.Revision, 0))
            if ($insNorm -gt $pkgNorm) {
                Fail "A versao instalada (v$installedVersion) e mais recente que a do pacote (v$version). Rode com -Force para fazer downgrade."
            }
        }
    }

    # Verificacao de integridade (SHA256.txt ao lado do exe)
    $shaFile = Join-Path $sourceDir "SHA256.txt"
    if (Test-Path $shaFile) {
        $expected = (Get-Content $shaFile -TotalCount 1 -ErrorAction SilentlyContinue | ForEach-Object { ($_ -split '\s+')[0].ToLower() })
        $actual = (Get-FileHash -LiteralPath $Exe -Algorithm SHA256).Hash.ToLower()
        if ($expected -and $actual -ne $expected) {
            Fail "SHA-256 nao confere. Esperado: $expected. Atual: $actual."
        }
        Write-Ok "  [OK] Integridade SHA-256 verificada."
    } else {
        Write-WarnUi "  [!] SHA256.txt nao encontrado; verificacao de integridade ignorada."
    }

    # Verificacao de assinatura (falha fechada: segurança, nao pode ser bypass por -Force)
    try {
        $sig = Get-AuthenticodeSignature -LiteralPath $Exe -ErrorAction Stop
    } catch {
        Fail "Nao foi possivel verificar a assinatura digital. Instalacao abortada por seguranca."
    }
    if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notlike '*CN=Srpapai*') {
        Fail "Assinatura digital invalida. Instalacao abortada por seguranca."
    }
    Write-Ok "  [OK] Assinatura digital valida e confiavel."

    if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
        if (-not $Force -and -not $Quiet) {
            Write-WarnUi "  O PurgeX esta aberto e sera fechado para continuar a instalacao."
        }
        if (-not $Force -and $Quiet) { Fail "O PURGEX esta aberto. Feche-o ou rode com -Force." }
        try {
            Get-Process PurgeX -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 800
        } catch {}
        if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
            Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Wait -WindowStyle Hidden
            Start-Sleep -Milliseconds 600
            if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
                Fail "O PURGEX ainda esta aberto. Feche o app e tente de novo."
            }
        }
    }

    # Backup simples para rollback
    $backupExe = Join-Path $env:TEMP "PurgeX-backup-$([Guid]::NewGuid().ToString('N')).exe"
    $hadBackup = $false
    if (Test-Path $targetExe) { Copy-Item $targetExe $backupExe -Force; $hadBackup = $true }

    try {
        New-Item -ItemType Directory -Path $InstallDir -Force | Out-Null
        Copy-Item $Exe $targetExe -Force

        foreach ($extra in @("LEIA-ME.txt", "LICENSE", "EULA.txt", "sem-update.txt", "update-feed.txt", "SHA256.txt")) {
            $sourceExtra = Join-Path $sourceDir $extra
            if (Test-Path $sourceExtra) { Copy-Item $sourceExtra (Join-Path $InstallDir $extra) -Force }
        }

        # Copiar desinstalador para a pasta instalada (evita atalho quebrado)
        foreach ($unFile in @("desinstalar.ps1", "desinstalar.bat")) {
            $src = Join-Path $root $unFile
            if (Test-Path $src) { Copy-Item $src (Join-Path $InstallDir $unFile) -Force }
        }

        Write-Ok "  [OK] Arquivos copiados para $InstallDir"
    } catch {
        if ($hadBackup -and (Test-Path $backupExe)) {
            try { Copy-Item $backupExe $targetExe -Force; Write-WarnUi "  [!] Falha na instalacao; versao anterior restaurada." } catch {}
        }
        throw
    } finally {
        if ($hadBackup -and (Test-Path $backupExe)) { Remove-Item $backupExe -Force -ErrorAction SilentlyContinue }
    }

    $installedUninstallPs1 = Join-Path $InstallDir "desinstalar.ps1"
    $uninstallCmd = "powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$installedUninstallPs1`""
    $quietUninstallCmd = "$uninstallCmd -Force -Quiet"

    if (-not $NoStartMenu) {
        $menu = Join-Path $env:ProgramData "Microsoft\Windows\Start Menu\Programs\PurgeX"
        New-Item -ItemType Directory -Path $menu -Force | Out-Null
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut((Join-Path $menu "PURGEX.lnk"))
        $link.TargetPath = $targetExe
        $link.WorkingDirectory = $InstallDir
        $link.IconLocation = "$targetExe,0"
        $link.Description = "PURGEX - Diagnostico e otimizacao para Windows"
        $link.Save()
        $un = $shell.CreateShortcut((Join-Path $menu "Desinstalar PURGEX.lnk"))
        $un.TargetPath = "powershell.exe"
        $un.Arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$installedUninstallPs1`""
        $un.WorkingDirectory = $InstallDir
        $un.IconLocation = "$targetExe,0"
        $un.Description = "Remover o PURGEX deste computador"
        $un.Save()
        Write-Ok "  [OK] Atalhos do Menu Iniciar criados."
    }

    if (-not $NoDesktop) {
        $desktop = [Environment]::GetFolderPath("DesktopDirectory")
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut((Join-Path $desktop "PURGEX.lnk"))
        $link.TargetPath = $targetExe
        $link.WorkingDirectory = $InstallDir
        $link.IconLocation = "$targetExe,0"
        $link.Description = "PURGEX - Diagnostico e otimizacao para Windows"
        $link.Save()
        Write-Ok "  [OK] Atalho da area de trabalho criado."
    }

    if (-not $NoRegistry) {
        $sizeKb = [int]((Get-ChildItem $InstallDir -Recurse -File | Measure-Object -Sum Length).Sum / 1KB)
        $key = "HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PurgeX"
        New-Item -Path $key -Force | Out-Null
        Set-ItemProperty $key DisplayName "PURGEX"
        Set-ItemProperty $key DisplayVersion $version
        Set-ItemProperty $key Publisher "Srpapai"
        Set-ItemProperty $key URLInfoAbout "https://github.com/srpapai/purgex"
        Set-ItemProperty $key HelpLink "https://github.com/srpapai/purgex/issues"
        Set-ItemProperty $key InstallLocation $InstallDir
        Set-ItemProperty $key InstallDate (Get-Date -Format 'yyyyMMdd')
        Set-ItemProperty $key DisplayIcon $targetExe
        Set-ItemProperty $key UninstallString $uninstallCmd
        Set-ItemProperty $key QuietUninstallString $quietUninstallCmd
        Set-ItemProperty $key EstimatedSize $sizeKb
        Set-ItemProperty $key NoModify 1 -Type DWord
        Set-ItemProperty $key NoRepair 1 -Type DWord
        Write-Ok "  [OK] Registro de desinstalacao criado (v$version)."
    }

    Write-Host ""
    Write-Ok "  Instalacao concluida com sucesso."
    Write-Ui "  Configuracoes e historico permanecem em %AppData%\PurgeX."
    Write-Ui "  Log: $logPath"
    Write-Host ""

    if (-not $Quiet -and -not $NoLaunch) {
        $answer = Read-Host "  Abrir o PurgeX agora? (S/N)"
        if ($answer -match '^(s|sim|y|yes)$') {
            try { Start-Process -FilePath $targetExe -WorkingDirectory $InstallDir } catch { Write-WarnUi "  Nao foi possivel abrir o PurgeX: $($_.Exception.Message)" }
        }
    }
} finally {
    if ($transcriptStarted) { try { Stop-Transcript | Out-Null } catch {} }
}