param(
    [string]$MachineId = '',
    [string]$Name = '',
    [int]$Days = 0,
    [switch]$SelfTest
)

# Painel LOCAL do vendedor: emite chaves PURGEX sem servidor e sem internet.
# A chave privada fica apenas nesta pasta e nunca entra no pacote distribuido.
# Uso: emitir-chaves.bat   ou   powershell -File emitir-chaves.ps1 -SelfTest
$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $PSCommandPath
$keyPath = Join-Path $dir 'licenca-privada.xml'
$pubPath = Join-Path $dir 'LicensingPublicKey.cs'

function New-LicenseCode {
    param([string]$MachineId, [string]$Name, [int]$Days)
    if ([string]::IsNullOrWhiteSpace($MachineId)) { throw 'Informe o ID da maquina.' }
    if ([string]::IsNullOrWhiteSpace($Name)) { throw 'Informe o nome do cliente.' }
    if (-not (Test-Path -LiteralPath $keyPath)) { throw "Chave privada nao encontrada: $keyPath" }

    # Mesmo formato de gerar-licenca.ps1: JSON n/m/e assinado com RSA-2048/SHA-256.
    $fields = [ordered]@{ n = $Name.Trim(); m = $MachineId.Trim() }
    if ($Days -gt 0) { $fields['e'] = [DateTime]::UtcNow.AddDays($Days).ToString('o') }
    $json = $fields | ConvertTo-Json -Compress
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)

    $rsa = [Security.Cryptography.RSA]::Create()
    try {
        $rsa.FromXmlString([IO.File]::ReadAllText($keyPath))
        $sig = $rsa.SignData($bytes, [Security.Cryptography.HashAlgorithm]::Create('SHA256'))
    } finally { $rsa.Dispose() }
    return [Convert]::ToBase64String($bytes) + '.' + [Convert]::ToBase64String($sig)
}

function Test-AppAccepts {
    param([string]$Code)
    $parts = $Code.Split('.')
    if ($parts.Length -ne 2) { return $false }
    $bytes = [Convert]::FromBase64String($parts[0])
    $sig = [Convert]::FromBase64String($parts[1])
    $cs = [IO.File]::ReadAllText($pubPath)
    $m = [regex]::Match($cs, 'PublicXml\s*=\s*@"(?<x>.*?)";', 'Singleline')
    if (-not $m.Success) { throw 'Chave publica do app nao encontrada.' }
    $pub = $m.Groups['x'].Value.Replace('""', '"')
    $rsa = [Security.Cryptography.RSA]::Create()
    try {
        $rsa.FromXmlString($pub)
        $hash = [Security.Cryptography.HashAlgorithm]::Create('SHA256').ComputeHash($bytes)
        return $rsa.VerifyHash($hash, 'SHA256', $sig)
    } finally { $rsa.Dispose() }
}

if ($SelfTest) {
    try {
        $id = 'PX-0123456789ABCDEF'
        $perp = New-LicenseCode -MachineId $id -Name 'SelfTest' -Days 0
        $temp = New-LicenseCode -MachineId $id -Name 'SelfTest' -Days 2
        if (-not (Test-AppAccepts $perp)) { throw 'chave perpetua rejeitada pela chave publica' }
        if (-not (Test-AppAccepts $temp)) { throw 'chave com prazo rejeitada pela chave publica' }
        $a = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($temp.Split('.')[0])) | ConvertFrom-Json
        if ($a.n -ne 'SelfTest' -or $a.m -ne $id -or [string]::IsNullOrWhiteSpace($a.e)) { throw 'campos n/m/e incorretos' }
        $b = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($perp.Split('.')[0])) | ConvertFrom-Json
        if ($b.PSObject.Properties.Name -contains 'e') { throw 'chave perpetua levou data de expiracao' }
        Write-Host 'OK   chaves emitidas pelo painel sao aceitas pela chave publica do app'
        Write-Host 'OK   formato n/m/e identico ao gerar-licenca.ps1'
        exit 0
    } catch {
        Write-Host "FALHA $($_.Exception.Message)"
        exit 1
    }
}

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$bg    = [Drawing.Color]::FromArgb(12, 12, 12)
$card  = [Drawing.Color]::FromArgb(26, 26, 26)
$fg    = [Drawing.Color]::White
$faint = [Drawing.Color]::FromArgb(168, 168, 168)
$red   = [Drawing.Color]::FromArgb(255, 150, 150)
$font  = New-Object System.Drawing.Font('Segoe UI', 10)
$mono  = New-Object System.Drawing.Font('Consolas', 9)

$form = New-Object System.Windows.Forms.Form
$form.Text = 'PURGEX - Emitir chave'
$form.Size = New-Object System.Drawing.Size(660, 580)
$form.StartPosition = 'CenterScreen'
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.BackColor = $bg
$form.ForeColor = $fg
$form.Font = $font

function Add-Label([string]$text, [int]$x, [int]$y, [int]$w, [int]$h, [bool]$bold = $false) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text = $text
    $l.Location = New-Object System.Drawing.Point($x, $y)
    $l.Size = New-Object System.Drawing.Size($w, $h)
    $l.ForeColor = $faint
    $l.BackColor = [Drawing.Color]::Transparent
    if ($bold) { $l.Font = New-Object System.Drawing.Font('Segoe UI', 10, [Drawing.FontStyle]::Bold) }
    $form.Controls.Add($l)
    return $l
}

function Add-TextBox([string]$name, [int]$x, [int]$y, [int]$w, [int]$h) {
    $t = New-Object System.Windows.Forms.TextBox
    $t.Name = $name
    $t.Location = New-Object System.Drawing.Point($x, $y)
    $t.Size = New-Object System.Drawing.Size($w, $h)
    $t.BackColor = [Drawing.Color]::FromArgb(38, 38, 38)
    $t.ForeColor = $fg
    $t.BorderStyle = 'FixedSingle'
    $form.Controls.Add($t)
    return $t
}

function Add-Button([string]$name, [string]$text, [int]$x, [int]$y, [int]$w, [int]$h) {
    $b = New-Object System.Windows.Forms.Button
    $b.Name = $name
    $b.Text = $text
    $b.Location = New-Object System.Drawing.Point($x, $y)
    $b.Size = New-Object System.Drawing.Size($w, $h)
    $b.BackColor = [Drawing.Color]::FromArgb(45, 45, 45)
    $b.ForeColor = $fg
    $b.FlatStyle = 'Flat'
    $b.FlatAppearance.BorderColor = [Drawing.Color]::FromArgb(90, 90, 90)
    $b.Cursor = [Windows.Forms.Cursors]::Hand
    $form.Controls.Add($b)
    return $b
}

$title = Add-Label 'PURGEX' 28 18 300 26 $true
$title.ForeColor = $fg
$title.Font = New-Object System.Drawing.Font('Segoe UI', 15, [Drawing.FontStyle]::Bold)
Add-Label 'Painel local do vendedor · emissao de chaves por maquina e prazo' 28 48 600 20 | Out-Null

$panel = New-Object System.Windows.Forms.Panel
$panel.Location = New-Object System.Drawing.Point(24, 84)
$panel.Size = New-Object System.Drawing.Size(612, 310)
$panel.BackColor = $card
$form.Controls.Add($panel)

Add-Label 'Nome do cliente' 44 104 300 20 | Out-Null
$TxtName = Add-TextBox 'TxtName' 44 124 572 28
$TxtName.Text = $Name

Add-Label 'ID da maquina (enviado pelo cliente)' 44 166 400 20 | Out-Null
$TxtMachine = Add-TextBox 'TxtMachine' 44 186 430 28
$TxtMachine.Text = $MachineId
$BtnMachine = Add-Button 'BtnMachine' 'ID DESTE PC' 486 184 130 32

Add-Label 'Prazo em dias (0 = perpetua)' 44 228 260 20 | Out-Null
$NumDays = New-Object System.Windows.Forms.NumericUpDown
$NumDays.Name = 'NumDays'
$NumDays.Location = New-Object System.Drawing.Point(44, 250)
$NumDays.Size = New-Object System.Drawing.Size(170, 28)
$NumDays.Minimum = 0
$NumDays.Maximum = 3650
$NumDays.Value = [Math]::Min([Math]::Max($Days, 0), 3650)
$NumDays.BackColor = [Drawing.Color]::FromArgb(38, 38, 38)
$NumDays.ForeColor = $fg
$form.Controls.Add($NumDays)
Add-Label 'A chave privada fica so nesta pasta. Nunca envie licenca-privada.xml.' 226 238 390 44 | Out-Null

$BtnGenerate = Add-Button 'BtnGenerate' 'GERAR CHAVE' 44 300 180 38
$BtnCopy = Add-Button 'BtnCopy' 'COPIAR' 236 300 130 38
$BtnCopy.Enabled = $false
$LblStatus = Add-Label '' 44 350 572 34
$LblStatus.ForeColor = $fg

Add-Label 'Chave gerada' 44 408 300 20 | Out-Null
$TxtCode = Add-TextBox 'TxtCode' 44 428 572 88
$TxtCode.Multiline = $true
$TxtCode.ReadOnly = $true
$TxtCode.ScrollBars = 'Vertical'
$TxtCode.WordWrap = $true
$TxtCode.Font = $mono
$TxtCode.Text = ''
Add-Label 'Sem internet, sem servidor e sem telemetria. A assinatura e feita neste computador.' 24 530 612 24 | Out-Null

$form.AcceptButton = $BtnGenerate

$BtnMachine.Add_Click({
    $idFile = Join-Path $env:APPDATA 'PurgeX\machine-id.txt'
    if (Test-Path -LiteralPath $idFile) {
        $TxtMachine.Text = (Get-Content -LiteralPath $idFile -Raw).Trim()
        $LblStatus.ForeColor = $fg
        $LblStatus.Text = 'ID deste PC carregado. Para um cliente, cole o ID enviado por ele.'
    } else {
        $LblStatus.ForeColor = $red
        $LblStatus.Text = 'ID nao encontrado. Abra o PURGEX neste PC uma vez para gerar o arquivo.'
    }
})

$BtnGenerate.Add_Click({
    try {
        $days = [int]$NumDays.Value
        $code = New-LicenseCode -MachineId $TxtMachine.Text -Name $TxtName.Text -Days $days
        $TxtCode.Text = $code
        $BtnCopy.Enabled = $true
        $until = if ($days -gt 0) { [DateTime]::UtcNow.AddDays($days).ToString('dd/MM/yyyy') } else { 'sem expiracao' }
        $LblStatus.ForeColor = $fg
        $LblStatus.Text = "Chave para $($TxtMachine.Text.Trim()) ($($TxtName.Text.Trim())) · valida ate $until. Copie e envie."
    } catch {
        $LblStatus.ForeColor = $red
        $LblStatus.Text = $_.Exception.Message
    }
})

$BtnCopy.Add_Click({
    try {
        [Windows.Forms.Clipboard]::SetText($TxtCode.Text)
        $LblStatus.ForeColor = $fg
        $LblStatus.Text = 'Chave copiada. Envie ao cliente.'
    } catch {
        $LblStatus.ForeColor = $red
        $LblStatus.Text = 'Nao foi possivel copiar: ' + $_.Exception.Message
    }
})

[Windows.Forms.Application]::Run($form)
