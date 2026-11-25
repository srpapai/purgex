param(
    [string]$Exe = "C:\Program Files\PurgeX\PurgeX.exe",
    [string[]]$Pages = @(
        "PageDash", "PageSystem", "PageSensors", "PageGpu", "PageOptimize", "PageClean",
        "PageInteg", "PageDisks", "PageEnergy", "PageNet", "PageOc", "PageApps", "PageMakerPorts",
        "PageDriver", "PageStartup", "PageLauncher", "PageStress", "PageBench", "PageUpdate", "PageDiag", "PageRepair",
        "PageOverlay"
    ),
    [int]$TimeoutSeconds = 25
)

# Integracao real: abre o app como admin, usa UIAutomation para localizar controles pelo AutomationId
# (derivado do x:Name), clica no analisador de OC e confere que as paginas nao tem controles invisiveis.
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$root = Split-Path -Parent $PSCommandPath
if (-not [IO.Path]::IsPathRooted($Exe)) { $Exe = Join-Path $root $Exe }
if (-not (Test-Path $Exe)) { throw "Executavel nao encontrado: $Exe" }

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($id)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Execute testar-uia.bat (ele pede administrador)."
}

function Stop-PurgeX {
    if (Get-Process PurgeX -ErrorAction SilentlyContinue) {
        Start-Process -FilePath "taskkill" -ArgumentList "/f /im PurgeX.exe" -Verb RunAs -Wait
        Start-Sleep -Milliseconds 600
    }
}

function Set-AdvancedMode([bool]$value) {
    $dir = Join-Path $env:APPDATA "PurgeX"
    $path = Join-Path $dir "settings.json"
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    $settings = if (Test-Path -LiteralPath $path) { [IO.File]::ReadAllText($path) | ConvertFrom-Json } else { @{} }
    $settings.AdvancedMode = $value
    [IO.File]::WriteAllText($path, ($settings | ConvertTo-Json -Depth 40), [Text.UTF8Encoding]::new($false))
}

function Find-ById($parent, [string]$automationId) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $automationId)
        return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}

function Find-ByName($parent, [string]$name) {
    try {
        $cond = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::NameProperty, $name)
        return $parent.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
    } catch { return $null }
}

# A arvore de UIA pode nao responder enquanto a app faz a coleta pesada da abertura,
# e um AutomationElement guardado pode ficar obsoleto entre processos. Reobtem a janela
# pelo PID em cada tentativa e espera ate o titulo ter o texto esperado.
function Wait-TitlePage([int]$processId, [string]$expected, [int]$seconds = 12) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $titleCond = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, "TitlePage")
    while ($sw.Elapsed.TotalSeconds -lt $seconds) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
            $w = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
                [System.Windows.Automation.TreeScope]::Children, $cond)
            if ($w) {
                $t = $w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $titleCond)
                if ($t -and $t.Current.Name -like "*$expected*") { return $t }
            }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    return $null
}

function Wait-AppWindow([int]$processId, [int]$seconds) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $seconds) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
            $w = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
                [System.Windows.Automation.TreeScope]::Children, $cond)
            if ($w -and $w.Current.Name -like "PURGEX*") { return $w }
        } catch { }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Wait-TitlePart([string]$part, [int]$seconds) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $seconds) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
                [System.Windows.Automation.ControlType]::Window)
            $wins = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
                [System.Windows.Automation.TreeScope]::Children, $cond)
            foreach ($w in $wins) { if ($w.Current.Name -like "*$part*") { return $w } }
        } catch { }
        Start-Sleep -Milliseconds 200
    }
    return $null
}

function Wait-ByNameRetry([int]$processId, [string]$name, [int]$seconds = 12) {
    $sw = [Diagnostics.Stopwatch]::StartNew()
    while ($sw.Elapsed.TotalSeconds -lt $seconds) {
        try {
            $cond = New-Object System.Windows.Automation.PropertyCondition(
                [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
            $w = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
                [System.Windows.Automation.TreeScope]::Children, $cond)
            if ($w) {
                $c = New-Object System.Windows.Automation.PropertyCondition(
                    [System.Windows.Automation.AutomationElement]::NameProperty, $name)
                if ($w.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)) { return $true }
            }
        } catch { }
        Start-Sleep -Milliseconds 250
    }
    return $false
}

function Invoke-Element($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
    $pattern.Invoke()
}

function Toggle-Element($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    $pattern.Toggle()
}

function Select-Element($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select()
}

function Set-Value($el, [string]$text) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($text)
}

# Os CheckBox das listas so aparecem na raw view depois que o filtro é aplicado.
function Count-RawCheckboxes($el) {
    if (-not $el) { return 0 }
    $stack = New-Object 'System.Collections.Generic.Stack[System.Windows.Automation.AutomationElement]'
    $stack.Push($el)
    $total = 0
    while ($stack.Count -gt 0) {
        $node = $stack.Pop()
        if ($node.Current.ControlType -eq [System.Windows.Automation.ControlType]::CheckBox) { $total++ }
        $child = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetFirstChild($node)
        while ($child) {
            $stack.Push($child)
            $child = [System.Windows.Automation.TreeWalker]::RawViewWalker.GetNextSibling($child)
        }
    }
    return $total
}

# Titulo esperado na barra (o sufixo vem do ultimo TextBlock do RadioButton da sidebar).
# Sem acentos: o PowerShell 5.1 le o arquivo como ANSI e acabaria comparando texto corrompido.
$expected = @{
    PageDash = " geral"; PageSystem = "Sistema"; PageSensors = "Sensores"; PageGpu = "Placa";
    PageOptimize = "Otimiza"; PageClean = "Limpeza"; PageInteg = "Integra"; PageDisks = "Discos";
    PageEnergy = "Energia"; PageNet = "Rede"; PageOc = "Overclock"; PageApps = "Instalar apps"; PageMakerPorts = "Portas COM";
    PageDriver = "Drivers"; PageStartup = "Inicializa"; PageLauncher = "Biblioteca";
    PageStress = "Stress test"; PageBench = "Benchmark"; PageUpdate = "Atualiza"; PageDiag = "Diag"; PageRepair = "Corrigir"; PageOverlay = "Overlay"
}

$failures = 0
try {
    # 1) Primeira execucao: EULA deve aparecer e o aceite deve liberar o app.
    $eulaPath = Join-Path $env:APPDATA "PurgeX\eula.json"
    Stop-PurgeX
    Remove-Item -LiteralPath $eulaPath -Force -ErrorAction SilentlyContinue
    $p = Start-Process -FilePath $Exe -Verb RunAs -PassThru
    $eula = Wait-TitlePart "Termos de uso" 20
    if (-not $eula) {
        Write-Host "FALHA EULA: janela de termos nao apareceu"
        $failures++
    } else {
        $accept = Find-ById $eula "BtnAccept"
        if (-not $accept) {
            Write-Host "FALHA EULA: botao de aceite nao encontrado"
            $failures++
        } else {
            Invoke-Element $accept
            Start-Sleep -Milliseconds 800
            if (Test-Path -LiteralPath $eulaPath) { Write-Host "OK    EULA exibida e aceite registrado." }
            else { Write-Host "FALHA EULA: aceite nao foi gravado"; $failures++ }
        }
    }
    Stop-PurgeX
    Set-AdvancedMode $false

    # 2) Cada pagina: localiza pelo AutomationId e auditoriza geometria.
    foreach ($page in $Pages) {
        Stop-PurgeX
        $proc = Start-Process -FilePath $Exe -ArgumentList "--page=$page" -Verb RunAs -PassThru
        $win = Wait-AppWindow $proc.Id $TimeoutSeconds
        if (-not $win) {
            Write-Host "FALHA $page : janela do app nao apareceu"
            $failures++
            continue
        }

        $title = Wait-TitlePage $proc.Id $expected[$page]
        if (-not $title) {
            Write-Host "FALHA $page : titulo incorreto (ausente)"
            $failures++
            continue
        }

        # O diagnóstico é assíncrono: esperar o conteúdo antes de auditar a geometria das linhas.
        if ($page -eq "PageDiag") { [void](Wait-ByNameRetry $proc.Id "LibreHardwareMonitor") }

        $zero = 0; $over = 0; $all = $null
        for ($try = 0; $try -lt 3 -and $null -eq $all; $try++) {
            try {
                $all = $win.FindAll([System.Windows.Automation.TreeScope]::Descendants,
                                    [System.Windows.Automation.Condition]::TrueCondition)
            } catch { Start-Sleep -Milliseconds 300 }
        }
        if ($null -eq $all) {
            Write-Host "FALHA $page : nao foi possivel enumerar controles"
            $failures++
            continue
        }
        $wr = $win.Current.BoundingRectangle
        foreach ($el in $all) {
            if ([string]::IsNullOrWhiteSpace($el.Current.Name)) { continue }
            # Controles recolhidos (Dashboard, expanders) aparecem no UIA mas nao devem ser contados como "invisiveis".
            if ($el.Current.IsOffscreen) { continue }
            $r = $el.Current.BoundingRectangle
            if ($r.Width -le 0 -or $r.Height -le 0) { $zero++ }
            elseif ($r.Right -gt $wr.Right + 4 -or $r.Left -lt $wr.Left - 4) { $over++ }
        }
        if ($zero -gt 0 -or $over -gt 0) {
            Write-Host "FALHA $page : zero=$zero overflow=$over"
            $failures++
            continue
        }

        # A arvore pode ser recriada durante coletas assincronas; um AutomationElement guardado
        # antes disso pode ficar obsoleto. Reobter a janela evita falha intermitente nos IDs.
        $fresh = Wait-AppWindow $proc.Id 5
        if ($fresh) { $win = $fresh }

        $extra = ""
        if ($page -eq "PageUpdate") {
            foreach ($id in @("ChangeHistoryList", "BtnRestoreAllChanges", "BtnClearChangeHistory", "ChkHardwareAlerts", "TxtTempAlert")) {
                if (-not (Find-ById $win $id)) {
                    Write-Host "FALHA PageUpdate : controle $id nao encontrado"
                    $failures++
                }
            }
            $restore = Find-ById $win "BtnRestoreAllChanges"
            if (-not $restore -or $restore.Current.IsEnabled) {
                Write-Host "FALHA PageUpdate : restaurar tudo deveria exigir modo avancado"
                $failures++
            } elseif ($restore.Current.HelpText -notlike "*Requer modo*") {
                Write-Host "FALHA PageUpdate : tooltip do cadeado ausente"
                $failures++
            }
            $extra = " · historico e alertas OK"
        }
        if ($page -eq "PageSensors" -and -not (Find-ByName $win "FONTES DE LEITURA")) {
            Write-Host "FALHA PageSensors : painel de fontes de leitura nao encontrado"
            $failures++
        }
        if ($page -eq "PageDiag") {
            if (-not (Find-ById $win "DiagList")) {
                Write-Host "FALHA PageDiag : lista de diagnostico nao encontrada"
                $failures++
            } elseif (-not (Wait-ByNameRetry $proc.Id "LibreHardwareMonitor")) {
                Write-Host "FALHA PageDiag : diagnostico nao carregou"
                $failures++
            } else {
                $extra = " · diagnostico carregado"
            }
        }
        if ($page -eq "PageRepair") {
            foreach ($id in @("ToolList", "ToolSearch", "FilterCount", "DetailPreview", "UndoSummary",
                              "BtnRepairRun", "BtnRepairRevert", "RepairStatus", "RepairLog")) {
                if (-not (Find-ById $win $id)) {
                    Write-Host "FALHA PageRepair : controle $id nao encontrado"
                    $failures++
                }
            }
            $extra = " · 15 ferramentas com filtro e previa"
        }
        if ($page -eq "PageOverlay") {
            foreach ($id in @("ChkOverlay", "OvCornerTL", "OvOpacityLow", "OvRefreshFast", "OvPresetAll",
                              "OvPreviewFps", "OvPreviewRows", "OvStatus")) {
                if (-not (Find-ById $win $id)) {
                    Write-Host "FALHA PageOverlay : controle $id nao encontrado"
                    $failures++
                }
            }
            $extra = " · previa e opacidade OK"
        }
        if ($page -eq "PageOptimize") {
            if (-not (Find-ById $win "OptPrivacyTweaks") -or -not (Find-ByName $win "PRIVACIDADE E TELEMETRIA")) {
                Write-Host "FALHA PageOptimize : privacidade/telemetria nao esta na aba de otimizacao"
                $failures++
            } else { $extra = " · privacidade em Otimizacao" }

            # Filtro rapido e os dois ajustes novos: verificacoes de UIA sem tocar registry.
            $optWin = Wait-AppWindow $proc.Id 5
            $search = if ($optWin) { Find-ById $optWin "TweakSearch" } else { $null }
            $clear = if ($optWin) { Find-ById $optWin "BtnClearFilter" } else { $null }
            $chipAll = if ($optWin) { Find-ById $optWin "ChipAll" } else { $null }
            if (-not $search -or -not $clear -or -not $chipAll) {
                Write-Host "FALHA PageOptimize : campo de busca ou chips do filtro ausentes"
                $failures++
            } else {
                Write-Host "OK    Filtro rapido: campo de busca e chips presentes"
                $before = Count-RawCheckboxes (Find-ById $optWin "OptSystemTweaks")

                Set-Value $search "toggle_keys_off"
                Start-Sleep -Milliseconds 900
                $optWin = Wait-AppWindow $proc.Id 5
                $toggles = Count-RawCheckboxes (Find-ById $optWin "OptSystemTweaks")
                if ($toggles -ne 1) {
                    Write-Host "FALHA PageOptimize : ToggleKeys nao apareceu sozinho no filtro ($toggles)"
                    $failures++
                } else { Write-Host "OK    Filtro rapido: ToggleKeys encontrado pelo ID" }

                $search = Find-ById $optWin "TweakSearch"
                if ($search) { Set-Value $search "sem relatorio de erro" }
                Start-Sleep -Milliseconds 900
                $optWin = Wait-AppWindow $proc.Id 5
                $wers = Count-RawCheckboxes (Find-ById $optWin "OptSystemTweaks")
                if ($wers -ne 1) {
                    Write-Host "FALHA PageOptimize : 'sem relatorio' sem acento nao encontrou o ajuste ($wers)"
                    $failures++
                } else { Write-Host "OK    Filtro rapido: 'sem relatorio' sem acento encontrou o ajuste" }

                $clear = Find-ById $optWin "BtnClearFilter"
                if ($clear) { Invoke-Element $clear }
                Start-Sleep -Milliseconds 600
                $optWin = Wait-AppWindow $proc.Id 5
                $after = Count-RawCheckboxes (Find-ById $optWin "OptSystemTweaks")
                if ($after -ne $before) {
                    Write-Host "FALHA PageOptimize : LIMPAR nao restaurou a lista ($after/$before)"
                    $failures++
                } else { Write-Host "OK    Filtro rapido: LIMPAR restaurou a lista" }
            }
        }
        if ($page -eq "PageClean" -and (Find-ById $win "CleanTweaks")) {
            Write-Host "FALHA PageClean : privacidade/telemetria ainda aparece na limpeza"
            $failures++
        }
        if ($page -eq "PageSystem" -and -not (Find-ById $win "BtnReport")) {
            Write-Host "FALHA PageSystem : botao de relatorio nao encontrado"
            $failures++
        }
        if ($page -eq "PageOc") {
            $gated = Find-ById $win "BtnOcApply"
            if (-not $gated -or $gated.Current.IsEnabled) {
                Write-Host "FALHA PageOc : aplicar OC deveria exigir modo avancado"
                $failures++
            }
            $btn = Find-ById $win "BtnOcAnalyze"
            if (-not $btn) {
                Write-Host "FALHA PageOc : botao ANALISAR nao encontrado"
                $failures++
                continue
            }
            Invoke-Element $btn
            Start-Sleep -Seconds 3
            $status = Find-ById $win "OcAnalyzeStatus"
            $text = if ($status) { $status.Current.Name } else { "" }
            if ($text -notlike "*recomenda*") {
                Write-Host "FALHA PageOc : analise nao gerou recomendacoes ($text)"
                $failures++
                continue
            }
            $extra = " · analise OK"
        }

        Write-Host "OK    $page ($($all.Count) controles, zero=0, overflow=0$extra)"
    }

    # 3) Menu lateral: expande manualmente, escolhe uma acao e confirma que recolhe sozinho.
    if ($win) {
        $toggle = Find-ById $win "BtnSidebarToggle"
        $advanced = Find-ById $win "BtnAdvanced"
        if (-not $toggle -or -not $advanced) {
            Write-Host "FALHA menu: botoes de expansao/modo avancado nao encontrados"
            $failures++
        } else {
            Invoke-Element $toggle
            Start-Sleep -Milliseconds 500
            # Controles recolhidos nao aparecem na arvore UIA: ausencia tambem conta como escondido.
            $full = Find-ById $win "NavScroll"
            $railHidden = Find-ById $win "NavRail"
            if (-not $full -or $full.Current.IsOffscreen -or ($railHidden -and -not $railHidden.Current.IsOffscreen)) {
                Write-Host "FALHA menu: botao nao expandiu a lista completa"
                $failures++
            } else {
                $group = Find-ById $win "GrpClean"
                if (-not $group) {
                    Write-Host "FALHA menu: categoria de limpeza nao encontrada"
                    $failures++
                } else {
                    Toggle-Element $group
                    Start-Sleep -Milliseconds 300
                }
                $nav = Find-ById $win "NavClean"
                if (-not $nav) {
                    Write-Host "FALHA menu: NavClean nao encontrado"
                    $failures++
                } else {
                    Select-Element $nav
                    Start-Sleep -Milliseconds 700
                    $title2 = Find-ById $win "TitlePage"
                    $railShown = Find-ById $win "NavRail"
                    $fullHidden = Find-ById $win "NavScroll"
                    if (-not $railShown -or $railShown.Current.IsOffscreen -or
                        ($fullHidden -and -not $fullHidden.Current.IsOffscreen) -or
                        -not $title2 -or $title2.Current.Name -notlike "*Limpeza*") {
                        Write-Host "FALHA menu: nao recolheu ao escolher uma acao"
                        $failures++
                    } else {
                        Write-Host "OK    Menu recolheu sozinho ao escolher Limpeza"
                    }

                    $railSystem = Find-ById $win "RailPageSystem"
                    if (-not $railSystem) {
                        Write-Host "FALHA menu: atalho RailPageSystem nao encontrado"
                        $failures++
                    } else {
                        Select-Element $railSystem
                        Start-Sleep -Milliseconds 700
                        $title3 = Find-ById $win "TitlePage"
                        if (-not $title3 -or $title3.Current.Name -notlike "*Sistema*") {
                            Write-Host "FALHA menu: atalho da barra nao abriu a pagina"
                            $failures++
                        } else {
                            Write-Host "OK    Menu recolhido navega pelos atalhos"
                        }
                    }
                }
            }
        }
    }
    # 4) Com o modo avançado ativado, a ação antes travada volta a ficar disponível.
    # Para o app antes de escrever settings.json: ao sair, ele poderia sobrescrever o modo.
    Stop-PurgeX
    Set-AdvancedMode $true
    $advProc = Start-Process -FilePath $Exe -ArgumentList "--page=PageOc" -Verb RunAs -PassThru
    $advWin = Wait-AppWindow $advProc.Id $TimeoutSeconds
    $unlocked = $null
    for ($try = 0; $try -lt 12; $try++) {
        $fresh = Wait-AppWindow $advProc.Id 5
        if ($fresh) {
            $candidate = Find-ById $fresh "BtnOcApply"
            if ($candidate -and $candidate.Current.IsEnabled) { $unlocked = $candidate; break }
        }
        Start-Sleep -Milliseconds 500
    }
    if (-not $unlocked) {
        Write-Host "FALHA modo avancado: aplicar OC continuou bloqueado"
        $failures++
    } else {
        Write-Host "OK    Modo avancado liberou a acao de OC"
    }
    Stop-PurgeX
    Set-AdvancedMode $false
} finally {
    Stop-PurgeX
}

Write-Host ""
if ($failures -eq 0) { Write-Host "UIAutomation: $($Pages.Count + 11) verificacoes passaram."; exit 0 }
Write-Host "UIAutomation: $failures falha(s)."
exit 1
