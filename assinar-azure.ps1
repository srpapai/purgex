param(
    [string[]]$Exe
)

# Assina executáveis do PurgeX com Azure Trusted Signing (Microsoft).
# Não coloca segredos no repo: autenticação via DefaultAzureCredential
# (az login, AZURE_CLIENT_ID/AZURE_TENANT_ID/AZURE_CLIENT_SECRET, Managed Identity etc.).
#
# Variáveis necessárias:
#   AZURE_SIGN_DLIB      Caminho para Azure.CodeSigning.Dlib.dll
#   AZURE_SIGN_METADATA  Caminho para metadata.json (Endpoint, CodeSigningAccountName, CertificateProfileName)
#
# Alternativa à metadata.json: definir as 3 variáveis abaixo e o script gera um metadata temporário.
#   AZURE_CODESIGN_ENDPOINT
#   AZURE_CODESIGN_ACCOUNT
#   AZURE_CODESIGN_PROFILE
#
# Opcional:
#   AZURE_SIGN_TIMESTAMP  URL de timestamp (padrão: http://timestamp.acs.microsoft.com)
#   AZURE_SIGN_DESCRIPTION Descrição (padrão: PurgeX)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSCommandPath

function Find-SignTool {
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($base in @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", "$env:ProgramFiles\Windows Kits\10\bin")) {
        if (-not (Test-Path -LiteralPath $base)) { continue }
        $found = Get-ChildItem -LiteralPath $base -Directory -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending |
            ForEach-Object { Join-Path $_.FullName 'x64\signtool.exe' } |
            Where-Object { Test-Path -LiteralPath $_ } |
            Select-Object -First 1
        if ($found) { return $found }
    }
    throw 'signtool.exe não encontrado. Instale o Windows SDK.'
}

function Resolve-Targets {
    if ($Exe -and $Exe.Count -gt 0) {
        return @($Exe | ForEach-Object {
            $p = if ([IO.Path]::IsPathRooted($_)) { $_ } else { Join-Path $root $_ }
            if (-not (Test-Path -LiteralPath $p)) { throw "Executável não encontrado: $p" }
            (Resolve-Path -LiteralPath $p).Path
        })
    }
    $targets = [System.Collections.Generic.List[string]]::new()
    foreach ($rel in @('..\PurgeX-dist\PurgeX.exe','..\PurgeX-dist\PurgeX-x86.exe','dist\PurgeX.exe','dist32\PurgeX-x86.exe','bin\Release\net8.0-windows\PurgeX.exe')) {
        $p = Join-Path $root $rel
        if (Test-Path -LiteralPath $p) { $targets.Add((Resolve-Path -LiteralPath $p).Path) }
    }
    $paraMim = Join-Path $root '..\PurgeX-para-mim'
    if (Test-Path -LiteralPath $paraMim) {
        Get-ChildItem -LiteralPath $paraMim -Directory -Filter 'PurgeX-v*' -ErrorAction SilentlyContinue | ForEach-Object {
            $p = Join-Path $_.FullName 'PurgeX.exe'
            if (Test-Path -LiteralPath $p) { $targets.Add((Resolve-Path -LiteralPath $p).Path) }
        }
    }
    if ($targets.Count -eq 0) { throw 'Nenhum executável encontrado. Passe -Exe ou rode o publish primeiro.' }
    return @($targets | Select-Object -Unique)
}

$dlib = $env:AZURE_SIGN_DLIB
if ([string]::IsNullOrWhiteSpace($dlib) -or -not (Test-Path -LiteralPath $dlib)) {
    throw 'Defina AZURE_SIGN_DLIB com o caminho para Azure.CodeSigning.Dlib.dll.'
}
$dlib = (Resolve-Path -LiteralPath $dlib).Path

$metadata = $env:AZURE_SIGN_METADATA
$tempMetadata = $null
try {
    if ([string]::IsNullOrWhiteSpace($metadata)) {
        $endpoint = $env:AZURE_CODESIGN_ENDPOINT
        $account = $env:AZURE_CODESIGN_ACCOUNT
        $profile = $env:AZURE_CODESIGN_PROFILE
        if ([string]::IsNullOrWhiteSpace($endpoint) -or [string]::IsNullOrWhiteSpace($account) -or [string]::IsNullOrWhiteSpace($profile)) {
            throw 'Defina AZURE_SIGN_METADATA ou AZURE_CODESIGN_ENDPOINT/AZURE_CODESIGN_ACCOUNT/AZURE_CODESIGN_PROFILE.'
        }
        $tempMetadata = Join-Path $env:TEMP ("purgex-azure-codesign-{0}.json" -f [guid]::NewGuid().ToString('N'))
        @{ Endpoint = $endpoint; CodeSigningAccountName = $account; CertificateProfileName = $profile } |
            ConvertTo-Json -Compress | Set-Content -LiteralPath $tempMetadata -Encoding UTF8
        $metadata = $tempMetadata
    }
    if (-not (Test-Path -LiteralPath $metadata)) { throw "metadata.json não encontrado: $metadata" }
    $metadata = (Resolve-Path -LiteralPath $metadata).Path

    $timestamp = if ([string]::IsNullOrWhiteSpace($env:AZURE_SIGN_TIMESTAMP)) { 'http://timestamp.acs.microsoft.com' } else { $env:AZURE_SIGN_TIMESTAMP }
    $description = if ([string]::IsNullOrWhiteSpace($env:AZURE_SIGN_DESCRIPTION)) { 'PurgeX' } else { $env:AZURE_SIGN_DESCRIPTION }
    $signtool = Find-SignTool
    $targets = Resolve-Targets

    Write-Host "SignTool: $signtool"
    Write-Host "DLib: $dlib"
    Write-Host "Metadata: $metadata"
    Write-Host "Timestamp: $timestamp"

    foreach ($target in $targets) {
        Write-Host ""
        Write-Host "Assinando: $target"
        & $signtool sign /v /fd SHA256 /tr $timestamp /td SHA256 /d $description /dlib $dlib /dmdf $metadata $target
        if ($LASTEXITCODE -ne 0) { throw "Falha ao assinar $target" }
        & $signtool verify /pa /v $target
        if ($LASTEXITCODE -ne 0) { throw "Falha na verificação de $target" }
        $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLower() + '  ' + [IO.Path]::GetFileName($target)
        [IO.File]::WriteAllText((Join-Path (Split-Path -Parent $target) 'SHA256.txt'), $hash, [Text.Encoding]::ASCII)
        Write-Host "OK: $target"
    }

    Write-Host ""
    Write-Host 'Sucesso: executáveis assinados com Azure Trusted Signing e verificados.'
}
finally {
    if ($tempMetadata -and (Test-Path -LiteralPath $tempMetadata)) {
        Remove-Item -LiteralPath $tempMetadata -Force -ErrorAction SilentlyContinue
    }
}
