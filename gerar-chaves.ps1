# ATENCAO: gere as chaves APENAS UMA VEZ. Trocar a chave publica invalida todas as chaves ja entregues.
$ErrorActionPreference = "Stop"
$dir = Split-Path -Parent $PSCommandPath
$rsa = [Security.Cryptography.RSA]::Create(2048)
try {
    $priv = $rsa.ToXmlString($true)
    $pub = $rsa.ToXmlString($false)
} finally { $rsa.Dispose() }
[IO.File]::WriteAllText((Join-Path $dir "licenca-privada.xml"), $priv, (New-Object Text.UTF8Encoding($false)))
$nl = "`r`n"
$pubEsc = $pub.Replace('"','""')
$cs = 'namespace PurgeX;' + $nl + $nl + 'internal static class LicensingKeys' + $nl + '{' + $nl + '    internal const string PublicXml = @"' + $pubEsc + '";' + $nl + '}' + $nl
[IO.File]::WriteAllText((Join-Path $dir "LicensingPublicKey.cs"), $cs, (New-Object Text.UTF8Encoding($false)))
Write-Host "Chaves geradas. Guarde licenca-privada.xml em local seguro e nunca a envie junto do aplicativo."
