param(
    [Parameter(Mandatory = $true)]
    [string]$Exe
)

# Assinatura local de codigo: sem internet e sem timestamp. O certificado e autoassinado,
# guardado apenas no usuario atual e confiado somente neste PC. Nada e enviado a ninguem.
$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $Exe)) { throw "Executavel nao encontrado: $Exe" }

$subject = 'CN=Srpapai'
$cert = Get-ChildItem 'Cert:\CurrentUser\My' -CodeSigningCert |
    Where-Object { $_.Subject -eq $subject -and $_.HasPrivateKey } |
    Sort-Object NotAfter -Descending |
    Select-Object -First 1

if (-not $cert) {
    Write-Host 'Criando certificado de code signing CN=Srpapai (RSA-2048/SHA-256, 5 anos) ...'
    $cert = New-SelfSignedCertificate `
        -Type CodeSigningCert `
        -Subject $subject `
        -KeyAlgorithm RSA -KeyLength 2048 `
        -HashAlgorithm SHA256 `
        -CertStoreLocation 'Cert:\CurrentUser\My' `
        -NotAfter (Get-Date).AddYears(5)
}

# Confiar apenas no usuario atual: Root para a cadeia e TrustedPublisher para o publicador.
$cer = Join-Path $env:TEMP 'purgex-srpapai-code.cer'
Export-Certificate -Cert $cert -FilePath $cer -Type CERT -Force | Out-Null
$publicCert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2 -ArgumentList $cer
# X509Store evita o dialogo interativo de confirmacao do Import-Certificate na Root.
foreach ($name in @('Root', 'TrustedPublisher')) {
    $store = New-Object System.Security.Cryptography.X509Certificates.X509Store(
        $name, [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)
    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $exists = @($store.Certificates | Where-Object { $_.Thumbprint -eq $cert.Thumbprint })
        if ($exists.Count -eq 0) { $store.Add($publicCert) }
    } finally {
        $store.Close()
    }
}
Remove-Item -LiteralPath $cer -Force -ErrorAction SilentlyContinue

$signature = Set-AuthenticodeSignature -FilePath $Exe -Certificate $cert -HashAlgorithm SHA256
if ($signature.Status -ne 'Valid') {
    throw "Assinatura invalida: $($signature.Status) - $($signature.StatusMessage)"
}

Write-Host "Assinado por $($cert.Subject) :: SHA256, sem timestamp, valido ate $($cert.NotAfter.ToString('dd/MM/yyyy'))."
