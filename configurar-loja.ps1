param(
    [string]$EnvFile = "$env:LOCALAPPDATA\PurgeX-segredos\pagbank-loja.env",
    [string]$ProjectRef = "glvldfmsbkroeqkeyrac",
    [switch]$Producao
)

# Lê credenciais de um arquivo LOCAL e publica os segredos/funções da loja.
# Nada é impresso: valores nunca aparecem no console, no repositório ou em logs.
$ErrorActionPreference = 'Stop'

# Avisos de stderr dos comandos nativos nao podem virar erro terminante antes de conferir $LASTEXITCODE.
function Invoke-Quiet([string]$File, [string[]]$Arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $File @Arguments 2>&1 | Out-Null; return $LASTEXITCODE }
    finally { $ErrorActionPreference = $previous }
}

$required = @(
    'PAGBANK_TOKEN',
    'EMAIL_API_KEY',
    'EMAIL_FROM',
    'PLAN_30_CENTS',
    'PLAN_90_CENTS',
    'PLAN_365_CENTS'
)

if (-not (Test-Path -LiteralPath $EnvFile)) {
    throw "Arquivo local de credenciais não encontrado: $EnvFile"
}

$values = @{}
foreach ($line in @(Get-Content -LiteralPath $EnvFile -Encoding UTF8)) {
    if ($line -match '^\s*(#|$)') { continue }
    if ($line -match '^\s*([A-Za-z0-9_]+)\s*=\s*(.*)$') {
        $values[$Matches[1].ToUpperInvariant()] = $Matches[2].Trim()
    }
}

foreach ($name in $required) {
    if ([string]::IsNullOrWhiteSpace($values[$name])) { throw "Falta preencher $name no arquivo local." }
}
foreach ($name in @('PLAN_30_CENTS', 'PLAN_90_CENTS', 'PLAN_365_CENTS')) {
    $number = 0
    if (-not [int]::TryParse($values[$name], [ref]$number) -or $number -lt 100) {
        throw "$name deve ser um inteiro em centavos, maior ou igual a 100."
    }
}

# Trava de ambiente: por padrão a loja só pode apontar para o sandbox. A URL é
# validada antes de qualquer segredo ser enviado, para um arquivo local trocado
# não criar cobranças reais por engano. -Producao é opt-in explícito.
$baseUrl = $values['PAGBANK_BASE_URL']
if (-not [string]::IsNullOrWhiteSpace($baseUrl)) {
    $isSandbox = $false
    try {
        $pagbankHost = ([uri]$baseUrl).Host.ToLowerInvariant()
        $isSandbox = ($pagbankHost -eq 'sandbox.api.pagseguro.com')
    } catch {
        $isSandbox = $false
    }
    if (-not $isSandbox -and -not $Producao) {
        throw 'PAGBANK_BASE_URL nao aponta para o sandbox (sandbox.api.pagseguro.com). Abortando para nao criar cobrancas reais por engano. Se a troca de ambiente for intencional, execute com -Producao.'
    }
}

$temp = Join-Path $env:TEMP 'purgex-loja-segredos.env'
$lines = @()
foreach ($name in $required) { $lines += "$name=$($values[$name])" }
if (-not [string]::IsNullOrWhiteSpace($values['PAGBANK_BASE_URL'])) {
    $lines += "PAGBANK_BASE_URL=$($values['PAGBANK_BASE_URL'])"
}
[IO.File]::WriteAllText($temp, ($lines -join "`n"), (New-Object Text.UTF8Encoding($false)))

try {
    $supabase = (Get-Command supabase.cmd -ErrorAction Stop).Source
    $tokenFile = Join-Path $env:LOCALAPPDATA 'PurgeX-segredos\supabase-token.txt'
    if (Test-Path -LiteralPath $tokenFile) {
        $env:SUPABASE_ACCESS_TOKEN = [IO.File]::ReadAllText($tokenFile).Trim()
    }
    $remote = if ($ProjectRef) { @("--remote=$ProjectRef") } else { @() }
    Set-Location -LiteralPath $PSScriptRoot

    $code = Invoke-Quiet $supabase (@('secrets', 'set', '--env-file', $temp, '--yes') + $remote)
    if ($code -ne 0) { throw "Falha ao configurar segredos (exit=$code). Verifique o token local do Supabase." }

    $code = Invoke-Quiet $supabase (@('functions', 'deploy', 'loja-api', '--no-verify-jwt', '--use-api', '--yes') + $remote)
    if ($code -ne 0) { throw "Falha ao publicar loja-api (exit=$code)." }

    $code = Invoke-Quiet $supabase (@('functions', 'deploy', 'webhook-pagbank', '--no-verify-jwt', '--use-api', '--yes') + $remote)
    if ($code -ne 0) { throw "Falha ao publicar webhook-pagbank (exit=$code)." }

    Write-Output 'OK  segredos configurados e funcoes da loja publicadas (valores nunca exibidos).'
}
finally {
    Remove-Item -LiteralPath $temp -Force -ErrorAction SilentlyContinue
}
