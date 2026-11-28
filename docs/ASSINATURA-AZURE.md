# Assinatura com Azure Trusted Signing

Caminho recomendado para reduzir avisos do Defender/SmartScreen em builds públicos do PurgeX.

## O que você precisa

1. Conta Azure com permissão para criar recursos.
2. Recurso **Trusted Signing Account**.
3. **Identity Validation** aprovada (pessoa/empresa).
4. **Certificate Profile** (Public Trust) criado no account.
5. Autenticação local/CI via `DefaultAzureCredential`:
   - local: `az login`
   - CI: Service Principal / OIDC com `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_CLIENT_SECRET` ou federated credentials.

## Instalar dependências

- Windows SDK (para `signtool.exe`).
- Pacote NuGet `Microsoft.Trusted.Signing.Client` (contém `Azure.CodeSigning.Dlib.dll`).
- .NET runtime/SDK conforme o pacote exigir.

Exemplo para baixar o dlib em uma pasta local:

```powershell
nuget install Microsoft.Trusted.Signing.Client -OutputDirectory .\tools -ExcludeVersion
```

Depois localize `Azure.CodeSigning.Dlib.dll` dentro de `.\tools\Microsoft.Trusted.Signing.Client\bin\x64\`.

## Metadata

Crie um `metadata.json` **fora do repo** (ou gere por CI):

```json
{
  "Endpoint": "https://<regiao>.codesigning.azure.net/",
  "CodeSigningAccountName": "<account>",
  "CertificateProfileName": "<profile>"
}
```

## Assinar

Defina as variáveis de ambiente e rode o script:

```powershell
$env:AZURE_SIGN_DLIB = "C:\tools\Microsoft.Trusted.Signing.Client\bin\x64\Azure.CodeSigning.Dlib.dll"
$env:AZURE_SIGN_METADATA = "C:\segredos\purgex-codesign-metadata.json"
.\assinar-azure.ps1 -Exe "C:\Users\lyona\OneDrive\Documentos\Novo painel\PurgeX-para-mim\PurgeX-v0.73.5\PurgeX.exe"
```

Ou sem arquivo de metadata:

```powershell
$env:AZURE_SIGN_DLIB = "...\Azure.CodeSigning.Dlib.dll"
$env:AZURE_CODESIGN_ENDPOINT = "https://<regiao>.codesigning.azure.net/"
$env:AZURE_CODESIGN_ACCOUNT = "<account>"
$env:AZURE_CODESIGN_PROFILE = "<profile>"
.\assinar-azure.ps1
```

## Verificar

```powershell
signtool verify /pa /v .\PurgeX.exe
Get-AuthenticodeSignature .\PurgeX.exe | Format-List
```

## Observações

- O script atualiza `SHA256.txt` ao lado do `.exe` após assinar.
- Não commite metadata com dados sensíveis, segredos, tokens ou certificados.
- Para GitHub Releases públicos, assine o binário **antes** de anexar ao release.
- A assinatura local `CN=Srpapai` continua útil para builds pessoais neste PC; Azure Trusted Signing é para distribuição pública.