param(
    [string]$Out = 'licenca-privada.pem',
    [string]$PublicOut = 'licenca-publica.pem'
)

# =====================================================================
# PURGEX — converte licenca-privada.xml (XML RSA do .NET) para PEM.
# =====================================================================
# A privada vira PKCS#8 ("BEGIN PRIVATE KEY") e a pública vira SPKI
# ("BEGIN PUBLIC KEY"), formatos aceitos por WebCrypto nas Edge Functions.
#
# O XML de entrada é lido SEMPRE da pasta deste script. Os arquivos de
# saída relativos também são gravados nessa pasta; caminhos absolutos
# são usados como estão. Este script NÃO imprime o conteúdo das chaves,
# NÃO envia nada à rede, NÃO gera novas chaves e NÃO altera o app.
#
# Uso:
#   powershell -ExecutionPolicy Bypass -File .\converter-chave-servidor.ps1
#   powershell -ExecutionPolicy Bypass -File .\converter-chave-servidor.ps1 -Out C:\segredos\privada.pem -PublicOut C:\segredos\publica.pem
#
# Depois de converter: configure os segredos no Supabase e remova/guarde
# os PEMs fora do repositório. NUNCA commite nem inclua a privada no pacote.
# =====================================================================

$ErrorActionPreference = 'Stop'
$dir = Split-Path -Parent $PSCommandPath
$keyPath = Join-Path $dir 'licenca-privada.xml'

function Resolve-Saida([string]$Caminho) {
    if ([IO.Path]::IsPathRooted($Caminho)) { return $Caminho }
    return Join-Path $dir $Caminho
}

function Join-Bytes([byte[]]$A, [byte[]]$B) {
    $out = New-Object byte[] ($A.Length + $B.Length)
    [Array]::Copy($A, 0, $out, 0, $A.Length)
    [Array]::Copy($B, 0, $out, $A.Length, $B.Length)
    return $out
}

# Converte bytes big-endian sem sinal para BigInteger (funciona no .NET Framework).
function From-BigEndian([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -eq 0) { throw 'Parâmetro RSA vazio.' }
    # BigInteger do .NET lê little-endian com sinal no último byte.
    # Invertemos o big-endian do XML e acrescentamos 0 de sinal ao final.
    $copia = New-Object byte[] ($Bytes.Length + 1)
    for ($i = 0; $i -lt $Bytes.Length; $i++) {
        $copia[$i] = $Bytes[$Bytes.Length - 1 - $i]
    }
    $copia[$Bytes.Length] = 0
    return [System.Numerics.BigInteger]::new($copia)
}

# Volta para big-endian de tamanho fixo, como RSAParameters exige.
function To-FixedBigEndian([System.Numerics.BigInteger]$Valor, [int]$Tamanho) {
    $little = $Valor.ToByteArray()
    if ($little.Length -gt 1 -and $little[$little.Length - 1] -eq 0) {
        $little = $little[0..($little.Length - 2)]
    }
    if ($little.Length -gt $Tamanho) { throw 'Parâmetro RSA maior que o esperado.' }
    $out = New-Object byte[] $Tamanho
    for ($i = 0; $i -lt $little.Length; $i++) {
        $out[$Tamanho - 1 - $i] = $little[$i]
    }
    return $out
}

# Exponente costuma ser curto (3 bytes); mantemos o mínimo big-endian.
function To-MinimalBigEndian([System.Numerics.BigInteger]$Valor) {
    $little = $Valor.ToByteArray()
    if ($little.Length -gt 1 -and $little[$little.Length - 1] -eq 0) {
        $little = $little[0..($little.Length - 2)]
    }
    $out = New-Object byte[] $little.Length
    for ($i = 0; $i -lt $little.Length; $i++) {
        $out[$little.Length - 1 - $i] = $little[$i]
    }
    return $out
}

# --- Codificação DER mínima (só o necessário para RSA) -----------------
function Der-Length([int]$Tamanho) {
    if ($Tamanho -lt 128) { return [byte[]]@([byte]$Tamanho) }
    $temp = New-Object 'System.Collections.Generic.List[byte]'
    $v = $Tamanho
    while ($v -gt 0) {
        $temp.Insert(0, [byte]($v -band 0xFF))
        $v = $v -shr 8
    }
    $out = New-Object byte[] ($temp.Count + 1)
    $out[0] = [byte](0x80 -bor $temp.Count)
    for ($i = 0; $i -lt $temp.Count; $i++) { $out[$i + 1] = $temp[$i] }
    return $out
}

function Der-Tlv([byte]$Tag, [byte[]]$Conteudo) {
    $len = [byte[]](Der-Length $Conteudo.Length)
    $out = New-Object byte[] (1 + $len.Length + $Conteudo.Length)
    $out[0] = $Tag
    [Array]::Copy($len, 0, $out, 1, $len.Length)
    [Array]::Copy($Conteudo, 0, $out, 1 + $len.Length, $Conteudo.Length)
    return $out
}

function Der-Integer([byte[]]$BigEndian) {
    $i = 0
    while ($i -lt $BigEndian.Length - 1 -and $BigEndian[$i] -eq 0) { $i++ }
    $valor = $BigEndian[$i..($BigEndian.Length - 1)]
    if (($valor[0] -band 0x80) -ne 0) { $valor = Join-Bytes ([byte[]]@(0)) $valor }
    return Der-Tlv 0x02 $valor
}

function New-Pem([byte[]]$Der, [string]$Rotulo) {
    $b64 = [Convert]::ToBase64String($Der)
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.AppendLine("-----BEGIN $Rotulo-----")
    for ($i = 0; $i -lt $b64.Length; $i += 64) {
        [void]$sb.AppendLine($b64.Substring($i, [Math]::Min(64, $b64.Length - $i)))
    }
    [void]$sb.AppendLine("-----END $Rotulo-----")
    return $sb.ToString()
}

# Grava UTF-8 sem BOM e tenta restringir a ACL para o usuário atual, SYSTEM e Administradores.
function Write-Privado([string]$Caminho, [string]$Conteudo) {
    $utf8SemBom = New-Object System.Text.UTF8Encoding($false)
    [IO.File]::WriteAllText($Caminho, $Conteudo, $utf8SemBom)
    try {
        $acl = Get-Acl -LiteralPath $Caminho
        $acl.SetAccessRuleProtection($true, $false)
        foreach ($regra in @($acl.Access)) { $acl.RemoveAccessRule($regra) | Out-Null }
        $identidades = @(
            [Security.Principal.WindowsIdentity]::GetCurrent().Name,
            [Security.Principal.SecurityIdentifier]::new('S-1-5-18'),
            [Security.Principal.SecurityIdentifier]::new('S-1-5-32-544')
        )
        foreach ($id in $identidades) {
            $regra = New-Object System.Security.AccessControl.FileSystemAccessRule($id, 'FullControl', 'Allow')
            $acl.AddAccessRule($regra)
        }
        Set-Acl -LiteralPath $Caminho -AclObject $acl
    } catch {
        Write-Warning 'Não foi possível restringir as permissões do arquivo; configure manualmente.'
    }
}

try {
    if (-not (Test-Path -LiteralPath $keyPath)) {
        throw "XML da chave privada não encontrado na pasta do script."
    }

    $outPath = Resolve-Saida $Out
    $pubPath = Resolve-Saida $PublicOut
    if ([IO.Path]::GetFullPath($outPath) -ieq [IO.Path]::GetFullPath($pubPath)) {
        throw 'Os arquivos de saída privada e pública devem ser diferentes.'
    }

    [xml]$xml = [IO.File]::ReadAllText($keyPath)
    function Get-ParametroXml([string]$Nome) {
        $nos = $xml.SelectNodes("//*[local-name()='$Nome']")
        if ($nos.Count -ne 1) { throw 'XML de chave privada inválido ou incompleto.' }
        return [Convert]::FromBase64String($nos[0].InnerText.Trim())
    }

    $modBytes = Get-ParametroXml 'Modulus'
    $expBytes = Get-ParametroXml 'Exponent'
    $dBytes   = Get-ParametroXml 'D'
    $pBytes   = Get-ParametroXml 'P'
    $qBytes   = Get-ParametroXml 'Q'
    $dpBytes  = Get-ParametroXml 'DP'
    $dqBytes  = Get-ParametroXml 'DQ'
    $iqBytes  = Get-ParametroXml 'InverseQ'

    $tamMod = $modBytes.Length
    $tamPrimo = [int]($tamMod / 2)
    if ($tamMod -lt 128 -or ($tamMod % 2) -ne 0) { throw 'Módulo RSA inesperado.' }

    $parametros = New-Object System.Security.Cryptography.RSAParameters
    $parametros.Modulus  = To-FixedBigEndian (From-BigEndian $modBytes) $tamMod
    $parametros.Exponent = To-MinimalBigEndian (From-BigEndian $expBytes)
    $parametros.D        = To-FixedBigEndian (From-BigEndian $dBytes) $tamMod
    $parametros.P        = To-FixedBigEndian (From-BigEndian $pBytes) $tamPrimo
    $parametros.Q        = To-FixedBigEndian (From-BigEndian $qBytes) $tamPrimo
    $parametros.DP       = To-FixedBigEndian (From-BigEndian $dpBytes) $tamPrimo
    $parametros.DQ       = To-FixedBigEndian (From-BigEndian $dqBytes) $tamPrimo
    $parametros.InverseQ = To-FixedBigEndian (From-BigEndian $iqBytes) $tamPrimo

    # Confere que os parâmetros formam uma chave RSA válida antes de escrever.
    $rsa = [Security.Cryptography.RSA]::Create()
    try {
        $rsa.ImportParameters($parametros)
        $pub = $rsa.ExportParameters($false)
    } finally {
        $rsa.Dispose()
    }

    # rsaEncryption OBJECT IDENTIFIER 1.2.840.113549.1.1.1 + NULL.
    $oid = Der-Tlv 0x06 ([byte[]]@(0x2A, 0x86, 0x48, 0x86, 0xF7, 0x0D, 0x01, 0x01, 0x01))
    $nulo = Der-Tlv 0x05 ([byte[]]@())
    $algoritmo = Der-Tlv 0x30 (Join-Bytes $oid $nulo)

    # PKCS#1 RSAPrivateKey -> PKCS#8 PrivateKeyInfo.
    $partesPrivada = @(
        (Der-Integer ([byte[]]@(0))),
        (Der-Integer $parametros.Modulus),
        (Der-Integer $parametros.Exponent),
        (Der-Integer $parametros.D),
        (Der-Integer $parametros.P),
        (Der-Integer $parametros.Q),
        (Der-Integer $parametros.DP),
        (Der-Integer $parametros.DQ),
        (Der-Integer $parametros.InverseQ)
    )
    $conteudoPrivada = [byte[]]@()
    foreach ($parte in $partesPrivada) { $conteudoPrivada = Join-Bytes $conteudoPrivada $parte }
    $pkcs1 = Der-Tlv 0x30 $conteudoPrivada

    $conteudoPkcs8 = [byte[]]@()
    foreach ($parte in @((Der-Integer ([byte[]]@(0))), $algoritmo, (Der-Tlv 0x04 $pkcs1))) {
        $conteudoPkcs8 = Join-Bytes $conteudoPkcs8 $parte
    }
    $pkcs8 = Der-Tlv 0x30 $conteudoPkcs8

    # SubjectPublicKeyInfo com RSAPublicKey dentro da BIT STRING.
    $rsaPublica = Der-Tlv 0x30 (Join-Bytes (Der-Integer $pub.Modulus) (Der-Integer $pub.Exponent))
    $bitString = Der-Tlv 0x03 (Join-Bytes ([byte[]]@(0)) $rsaPublica)
    $conteudoPublica = Join-Bytes $algoritmo $bitString
    $spki = Der-Tlv 0x30 $conteudoPublica

    Write-Privado $outPath (New-Pem $pkcs8 'PRIVATE KEY')
    Write-Privado $pubPath (New-Pem $spki 'PUBLIC KEY')

    Write-Host 'Conversão concluída. Arquivos escritos:'
    Write-Host "  privada: $outPath"
    Write-Host "  pública: $pubPath"
    Write-Host 'Não commite os PEMs e não inclua a privada no pacote do app.'
} catch {
    # Mensagens fixas: nunca imprimir conteúdo de chave nem detalhes de exceção criptográfica.
    Write-Error 'Falha na conversão da chave. Confira o XML de origem e os caminhos de saída.'
    exit 1
}
