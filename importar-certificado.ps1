param(
    [Parameter(Mandatory = $true)]
    [string]$Pfx,
    [string]$SenhaArquivo
)

# Restaura o certificado de code signing em outro perfil/PC. Nada e enviado para a internet.
# Se -SenhaArquivo for informado, a senha e lida do arquivo DPAPI criado por backup-certificado.ps1.
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Pfx)) { throw "PFX nao encontrado: $Pfx" }

if ($SenhaArquivo) {
    if (-not (Test-Path -LiteralPath $SenhaArquivo)) { throw "Arquivo de senha nao encontrado: $SenhaArquivo" }
    # ConvertTo-SecureString sem -AsPlainText descriptografa o valor gerado por ConvertFrom-SecureString.
    $password = (Get-Content -LiteralPath $SenhaArquivo -Raw).Trim() | ConvertTo-SecureString
} else {
    $password = Read-Host 'Senha do PFX' -AsSecureString
}

$cert = Import-PfxCertificate -FilePath $Pfx -CertStoreLocation 'Cert:\CurrentUser\My' -Password $password
Write-Host "Importado: $($cert.Subject) :: $($cert.Thumbprint)"

# A confianca na raiz pode mostrar o aviso de seguranca do Windows uma vez; confirme manualmente.
$cer = Join-Path $env:TEMP 'purgex-srpapai-import.cer'
Export-Certificate -Cert $cert -FilePath $cer -Type CERT -Force | Out-Null
$publicCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $cer
foreach ($name in @('Root', 'TrustedPublisher')) {
    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store(
        $name, [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        if (@($store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint }).Count -eq 0) {
            $store.Add($publicCert)
        }
    } finally {
        $store.Close()
    }
}
Remove-Item -LiteralPath $cer -Force -ErrorAction SilentlyContinue
Write-Host 'Certificado importado e confiado neste usuario.'
