param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('PAGBANK_BASE_URL', 'PAGBANK_TOKEN', 'EMAIL_API_KEY', 'EMAIL_FROM', 'PLAN_30_CENTS', 'PLAN_90_CENTS', 'PLAN_365_CENTS', 'SUPABASE_TOKEN', 'CLOUDFLARE_TOKEN')]
    [string]$Name
)

# Copie o valor para a area de transferencia e rode este script.
# O valor é lido da area de transferencia, gravado no arquivo LOCAL e nunca exibido.
$ErrorActionPreference = 'Stop'

$secretsDir = Join-Path $env:LOCALAPPDATA 'PurgeX-segredos'
$value = (Get-Clipboard -Raw).Trim()
if ([string]::IsNullOrWhiteSpace($value)) { throw 'Area de transferencia vazia. Copie o valor antes de rodar.' }
if ($value -match '[\r\n]') { throw 'A area de transferencia contem mais de uma linha.' }

# Tokens de CLI ficam em arquivos proprios e nao dependem da loja:
# o assistente pode grava-los antes mesmo de existir pagbank-loja.env.
if ($Name -in @('SUPABASE_TOKEN', 'CLOUDFLARE_TOKEN')) {
    if (-not (Test-Path -LiteralPath $secretsDir)) { New-Item -ItemType Directory -Path $secretsDir -Force | Out-Null }
    $tokenName = if ($Name -eq 'SUPABASE_TOKEN') { 'supabase-token.txt' } else { 'cloudflare-token.txt' }
    $tokenFile = Join-Path $secretsDir $tokenName
    [IO.File]::WriteAllText($tokenFile, $value, (New-Object Text.UTF8Encoding($false)))
    Write-Output "OK  $Name gravado no arquivo local. Valor nao exibido."
    return
}

$file = Join-Path $secretsDir 'pagbank-loja.env'
if (-not (Test-Path -LiteralPath $file)) { throw "Arquivo ausente: $file" }

if ($Name -like 'PLAN_*_CENTS') {
    $number = 0
    if (-not [int]::TryParse($value, [ref]$number) -or $number -lt 100) {
        throw "$Name deve ser um inteiro em centavos, maior ou igual a 100."
    }
}

$text = [IO.File]::ReadAllText($file)
$pattern = "(?m)^$Name=.*$"
$replacement = [System.Text.RegularExpressions.MatchEvaluator] { param($match) "$Name=$value" }
if ([regex]::IsMatch($text, $pattern)) {
    $text = [regex]::Replace($text, $pattern, $replacement)
} else {
    $text = $text.TrimEnd() + "`n$Name=$value`n"
}
[IO.File]::WriteAllText($file, $text, (New-Object Text.UTF8Encoding($false)))

Write-Output "OK  $Name gravado no arquivo local. Valor nao exibido."
