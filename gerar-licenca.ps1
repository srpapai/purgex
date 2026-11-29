param(
    [string]$MachineId = "",
    [string]$Name = "Srpapai",
    [int]$Days = 0,
    [switch]$Install,
    [switch]$Force
)

# Gera uma chave de ativação assinada para um ID de máquina.
# A chave PRIVADA (licenca-privada.xml) fica só com você e nunca entra no pacote do app.
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $PSCommandPath
$keyPath = Join-Path $dir "licenca-privada.xml"
if (-not (Test-Path $keyPath)) { throw "Chave privada nao encontrada: $keyPath" }

if ([string]::IsNullOrWhiteSpace($MachineId)) {
    $idFile = Join-Path $env:APPDATA "PurgeX\machine-id.txt"
    if (-not (Test-Path $idFile)) { throw "ID nao encontrado. Abra o PURGEX uma vez e copie o ID da tela de ativacao, ou informe -MachineId." }
    $MachineId = (Get-Content $idFile -Raw).Trim()
}
if ([string]::IsNullOrWhiteSpace($MachineId)) { throw "ID da maquina vazio." }

$fields = [ordered]@{ n = $Name; m = $MachineId }
if ($Days -gt 0) { $fields['e'] = [DateTime]::UtcNow.AddDays($Days).ToString("o") }
$json = $fields | ConvertTo-Json -Compress
$bytes = [Text.Encoding]::UTF8.GetBytes($json)

$rsa = [Security.Cryptography.RSA]::Create()
try {
    $rsa.FromXmlString([IO.File]::ReadAllText($keyPath))
    $sig = $rsa.SignData($bytes, [Security.Cryptography.HashAlgorithm]::Create("SHA256"))
} finally { $rsa.Dispose() }

$code = [Convert]::ToBase64String($bytes) + "." + [Convert]::ToBase64String($sig)

if ($Install) {
    $target = Join-Path $env:APPDATA "PurgeX"
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    $licensePath = Join-Path $target "license.json"

    if (Test-Path -LiteralPath $licensePath) {
        if (-not $Force) {
            if ([Environment]::UserInteractive) {
                $answer = (Read-Host "license.json ja existe. Fazer backup e sobrescrever? (S/N)").Trim()
                if ($answer -notmatch '^(s|sim)$') {
                    Write-Host "Operacao cancelada. license.json nao foi alterado."
                    return
                }
            } else {
                Write-Host "license.json ja existe. Use -Force para sobrescrever em modo nao-interativo."
                return
            }
        }
        $stamp = [DateTime]::Now.ToString("yyyyMMdd-HHmmss")
        $backupPath = "$licensePath.bak-$stamp"
        Copy-Item -LiteralPath $licensePath -Destination $backupPath -Force
        Write-Host "Backup criado em: $backupPath"
    }

    [IO.File]::WriteAllText($licensePath, '{"Code":"' + $code + '"}')
    Write-Host "Chave instalada neste PC para $MachineId ($Name)."
} else {
    Write-Host "Chave para $MachineId ($Name):"
    Write-Host $code
}
