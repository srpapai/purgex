# Certificado autoassinado apenas para TESTES de assinatura do PURGEX.
# Para distribuicao, use um certificado de assinatura de codigo de uma autoridade confiavel.
param(
    [string]$PfxPath = "",
    [string]$Password = "purg-ex-teste"
)
$cert = New-SelfSignedCertificate `
    -Type CodeSigningCert `
    -Subject "CN=PURGEX (desenvolvimento)" `
    -KeyUsage DigitalSignature `
    -FriendlyName "PURGEX Desenvolvimento" `
    -CertStoreLocation "Cert:\CurrentUser\My"

Write-Host "Certificado criado. Impressao digital (thumbprint):"
Write-Host $cert.Thumbprint
Write-Host ""
Write-Host "Opcao 1 - certificado da loja:"
Write-Host "  `$env:PURGEX_CERT_THUMBPRINT = '$($cert.Thumbprint)'"
Write-Host "  .\assinar.bat"
if ($PfxPath) {
    $secure = ConvertTo-SecureString $Password -AsPlainText -Force
    Export-PfxCertificate -Cert $cert -FilePath $PfxPath -Password $secure | Out-Null
    Write-Host ""
    Write-Host "Opcao 2 - arquivo PFX exportado:"
    Write-Host "  PFX: $PfxPath"
    Write-Host "  `$env:PURGEX_CERT_PFX = '$PfxPath'"
    Write-Host "  `$env:PURGEX_CERT_PASSWORD = '$Password'"
    Write-Host "  .\assinar.bat"
}
Write-Host ""
Write-Host "Um certificado autoassinado ainda aparece como 'editor desconhecido' ate ser importado"
Write-Host "em 'Autoridades de Certificacao Raiz Confiaveis' e 'Editores Confiaveis' (ou via GPO)."
