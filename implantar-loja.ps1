param(
    [string]$ProjectRef = 'glvldfmsbkroeqkeyrac'
)

# Implantação completa da loja a partir de arquivos LOCAIS de credenciais.
# Nenhum valor é impresso: tokens e chaves ficam só em %LOCALAPPDATA%\PurgeX-segredos\.
# Uso: powershell -ExecutionPolicy Bypass -File .\implantar-loja.ps1
$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$secrets = Join-Path $env:LOCALAPPDATA 'PurgeX-segredos'
$envFile = Join-Path $secrets 'pagbank-loja.env'
$supabaseToken = Join-Path $secrets 'supabase-token.txt'
$cfToken = Join-Path $secrets 'cloudflare-token.txt'
$migration = Join-Path $root 'supabase\migrations\20261127000000_pagbank_loja.sql'
$base = 'https://purgex-license.lyon-alvarenga.workers.dev'

function Step([string]$text) { Write-Output "--> $text" }

# Comandos nativos escrevem avisos informativos no stderr. Com $ErrorActionPreference = 'Stop'
# isso virava erro terminante antes de conferir o codigo de saida. O resultado é decidido por $LASTEXITCODE.
function Invoke-Quiet([string]$File, [string[]]$Arguments) {
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { & $File @Arguments 2>&1 | Out-Null; return $LASTEXITCODE }
    finally { $ErrorActionPreference = $previous }
}

foreach ($file in @($envFile, $supabaseToken, $cfToken, $migration)) {
    if (-not (Test-Path -LiteralPath $file)) { throw "Arquivo ausente: $file" }
}

$supabaseEnv = [IO.File]::ReadAllText($envFile)
foreach ($name in @('PAGBANK_TOKEN', 'EMAIL_API_KEY', 'EMAIL_FROM', 'PLAN_30_CENTS', 'PLAN_90_CENTS', 'PLAN_365_CENTS')) {
    if ($supabaseEnv -notmatch "(?m)^\s*$name\s*=\s*\S+") { throw "Falta $name no arquivo local da loja." }
}

$env:SUPABASE_ACCESS_TOKEN = [IO.File]::ReadAllText($supabaseToken).Trim()
$env:CLOUDFLARE_API_TOKEN = [IO.File]::ReadAllText($cfToken).Trim()
if (-not $env:SUPABASE_ACCESS_TOKEN -or -not $env:CLOUDFLARE_API_TOKEN) {
    throw 'Tokens locais vazios. Renove supabase-token.txt e cloudflare-token.txt.'
}

$supabase = (Get-Command supabase.cmd -ErrorAction Stop).Source

Step 'Aplicando migration store_orders no Supabase'
$code = Invoke-Quiet $supabase @('db', 'query', '--file', $migration, "--remote=$ProjectRef", '--yes')
if ($code -ne 0) { throw "Falha na migration (exit=$code). Confira o token do Supabase." }

Step 'Configurando segredos e publicando loja-api / webhook-pagbank'
$code = Invoke-Quiet 'powershell' @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $root 'configurar-loja.ps1'), '-ProjectRef', $ProjectRef)
if ($code -ne 0) { throw 'Falha ao publicar as funções da loja.' }

Step 'Publicando o Worker com a rota /v1/loja e os assets /loja/'
Push-Location -LiteralPath (Join-Path $root 'cloudflare-worker')
try {
    # A site key do Turnstile é pública: precisa ir junto do deploy ou o binding some.
    $code = Invoke-Quiet 'npx.cmd' @('wrangler', 'deploy', '--var', 'TURNSTILE_SITE_KEY:0x4AAAAAAGUp1Hj_GHXr-rDK')
    if ($code -ne 0) { throw "Falha no deploy do Worker (exit=$code). Confira o token da Cloudflare." }
}
finally { Pop-Location }

Step 'Verificando endpoints públicos'
$checks = @(
    @{ Url = "$base/v1/health"; Method = 'GET'; Name = 'health' },
    @{ Url = "$base/loja/"; Method = 'GET'; Name = 'pagina da loja' },
    @{ Url = "$base/v1/loja"; Method = 'POST'; Name = 'planos'; Body = '{"action":"planos"}' }
)
$failed = 0
foreach ($check in $checks) {
    try {
        $params = @{ Uri = $check.Url; Method = $check.Method; TimeoutSec = 20; UseBasicParsing = $true }
        if ($check.Body) { $params['Body'] = $check.Body; $params['ContentType'] = 'application/json' }
        $response = Invoke-WebRequest @params
        Write-Output "OK  $($check.Name): HTTP $([int]$response.StatusCode)"
    } catch {
        Write-Output "FALHA $($check.Name): $($_.Exception.Message)"
        $failed++
    }
}

if ($failed -gt 0) { throw "$failed verificacao(oes) falharam; nao considere a implantacao concluida." }
Write-Output 'IMPLANTAÇÃO CONCLUÍDA. Próximo: teste Pix -> PAID -> chave -> e-mail em sandbox.'
