param(
    [string]$OutDir = (Join-Path (Split-Path $PSScriptRoot -Parent) 'PurgeX-para-mim\certificado')
)

# Exporta o certificado de code signing CN=Srpapai para uso pessoal.
# A senha do PFX fica protegida por DPAPI: so pode ser lida por este usuario neste PC.
# Nada e enviado para a internet.
$ErrorActionPreference = 'Stop'

$subject = 'CN=Srpapai'
$cert = Get-ChildItem 'Cert:\CurrentUser\My' -CodeSigningCert |
    Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1
if (-not $cert) { throw "Certificado $subject com chave privada nao encontrado." }

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$bytes = New-Object byte[] 32
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
$plain = [Convert]::ToBase64String($bytes)
$password = ConvertTo-SecureString $plain -AsPlainText -Force

$pfx = Join-Path $OutDir 'srpapai-code.pfx'
Export-PfxCertificate -Cert $cert -FilePath $pfx -Password $password -Force | Out-Null

$secret = Join-Path $OutDir 'srpapai-code.senha.dpapi'
(ConvertFrom-SecureString $password) | Out-File -LiteralPath $secret -Encoding ascii -Force

Write-Host "PFX: $pfx"
Write-Host "Senha protegida: $secret"
Write-Host "Valido ate $($cert.NotAfter.ToString('dd/MM/yyyy')). Guarde os dois arquivos; a senha so abre neste PC/usuario."
