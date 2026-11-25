param(
    [string]$Exe = "bin\Debug\net8.0-windows\PurgeX.exe",
    [string]$OutDir = "ui-tests",
    [string[]]$Pages = @(
        "PageDash", "PageOptimize", "PageClean", "PageInteg", "PageDisks",
        "PageEnergy", "PageNet", "PageOc", "PageApps", "PageMakerPorts", "PageDriver",
        "PageStartup", "PageLauncher", "PageStress", "PageBench", "PageUpdate", "PageDiag", "PageRepair", "PageOverlay"
    ),
    [int]$TimeoutSeconds = 20,
    [string]$Window = ""
)

# Teste de regressao de UI: abre cada pagina com --page, deixa o proprio WPF renderizar o PNG
# com --screenshot e confere que a imagem nao esta em branco. Nao depende do framebuffer do desktop.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSCommandPath
if (-not [IO.Path]::IsPathRooted($Exe)) { $Exe = Join-Path $root $Exe }
if (-not [IO.Path]::IsPathRooted($OutDir)) { $OutDir = Join-Path $root $OutDir }
if (-not (Test-Path $Exe)) { throw "Executavel nao encontrado: $Exe" }
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# Tamanho opcional da janela, para regressao de layout em ultrawide (ex.: -Window 3440x1440).
[double]$wantW = 0
[double]$wantH = 0
if ($Window) {
    $parts = $Window -split 'x', 2
    if ($parts.Count -ne 2 -or -not [double]::TryParse($parts[0], [ref]$wantW) -or -not [double]::TryParse($parts[1], [ref]$wantH)) {
        throw "Window invalido: $Window (use LARGURAxALTURA, ex.: 3440x1440)"
    }
}

# O app agora exige aceite dos termos. O teste de renderizacao nao clica; registra o aceite local
# somente para liberar a janela (o teste de integracao testar-uia.ps1 valida a tela de termos de verdade).
$eulaDir = Join-Path $env:APPDATA "PurgeX"
$eulaFile = Join-Path $eulaDir "eula.json"
if (-not (Test-Path -LiteralPath $eulaFile)) {
    New-Item -ItemType Directory -Path $eulaDir -Force | Out-Null
    '{"version":"1.0","accepted":true,"at":"' + (Get-Date -Format o) + '"}' |
        Set-Content -LiteralPath $eulaFile -Encoding UTF8
}

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($id)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Execute testar-ui.bat (ele pede administrador). O app exige elevacao."
}

function Stop-PurgeX {
    $p = Get-Process PurgeX -ErrorAction SilentlyContinue
    if ($p) { Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Verb RunAs -Wait; Start-Sleep -Milliseconds 700 }
}

$failures = 0
try {
    foreach ($page in $Pages) {
        $png = Join-Path $OutDir ($page + ".png")
        if (Test-Path $png) { Remove-Item $png -Force }
        Stop-PurgeX

        $args = @("--page=$page", "--screenshot=`"$png`"")
        if ($Window) { $args += "--window=$Window" }
        $proc = Start-Process -FilePath $Exe -ArgumentList $args -Verb RunAs -PassThru
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $lastSize = -1
        while ($sw.Elapsed.TotalSeconds -lt $TimeoutSeconds) {
            $size = if (Test-Path $png) { (Get-Item $png).Length } else { 0 }
            # Espera o arquivo existir, ter conteudo e parar de crescer (encoder ainda pode estar escrevendo).
            if ($size -gt 1000 -and $size -eq $lastSize) { break }
            if ($proc.HasExited -and $size -le 1000) { break }
            $lastSize = $size
            Start-Sleep -Milliseconds 300
        }
        $sw.Stop()

        if (-not (Test-Path $png) -or (Get-Item $png).Length -le 1000) {
            Write-Host "FALHA $page : nao gerou PNG valido em $($TimeoutSeconds)s (app fechou ou travou)"
            $failures++
            continue
        }

        $bmp = $null
        for ($try = 0; $try -lt 5 -and $null -eq $bmp; $try++) {
            try { $bmp = New-Object System.Drawing.Bitmap($png) }
            catch { Start-Sleep -Milliseconds 300 }
        }
        if ($null -eq $bmp) {
            Write-Host "FALHA $page : PNG nao pode ser lido"
            $failures++
            continue
        }
        try {
            $colors = @{}
            # Passo fixo: com 3440 px o passo proporcional antigo (28 px) perdia cores de paginas esparsas.
            $step = 6
            for ($y = 0; $y -lt $bmp.Height; $y += $step) {
                for ($x = 0; $x -lt $bmp.Width; $x += $step) {
                    $c = $bmp.GetPixel($x, $y)
                    $key = "$($c.R),$($c.G),$($c.B)"
                    $colors[$key] = 1 + [int]$colors[$key]
                }
            }
            $top = ($colors.Values | Measure-Object -Maximum).Maximum
            $total = ($colors.Values | Measure-Object -Sum).Sum
            $tamanhoErrado = $Window -and ($bmp.Width -ne $wantW -or $bmp.Height -ne $wantH)
            if ($tamanhoErrado -or $bmp.Width -lt 800 -or $bmp.Height -lt 600 -or $colors.Count -lt 12 -or ($top / $total) -gt 0.98) {
                Write-Host "FALHA $page : imagem suspeita ($($bmp.Width)x$($bmp.Height), $($colors.Count) cores)"
                $failures++
            } else {
                Write-Host "OK    $page ($($bmp.Width)x$($bmp.Height), $($colors.Count) cores)"
            }
        } finally { $bmp.Dispose() }
    }
} finally { Stop-PurgeX }

Write-Host ""
if ($failures -eq 0) { Write-Host "UI: $($Pages.Count) paginas renderizadas sem falha."; exit 0 }
Write-Host "UI: $failures falha(s) em $($Pages.Count) paginas."
exit 1
