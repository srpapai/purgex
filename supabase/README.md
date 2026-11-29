# PURGEX — licenças no Supabase

Esta pasta contém a parte de servidor do sistema de licenças: schema Postgres, seis Edge Functions e o guia de operação.
**Nada aqui altera o aplicativo.** A tranca local continua igual; o servidor apenas assina, revoga, limita ativações e fornece a hora confiável.

> ⚠️ **A chave privada nunca vai para o repositório, para o `.exe`, para o navegador nem para o pacote distribuído.**
> Hoje ela está em `licenca-privada.xml` (ignorado pelo Git). No servidor ela vive somente como segredo `LICENSE_PRIVATE_PEM`.
> O mesmo vale para os PEMs gerados pelo conversor: configure os segredos e remova/guarde os arquivos fora do repositório. Se o seu fork ainda não ignora `*.pem`, adicione a entrada ao `.gitignore` antes de qualquer `git add`.

## 1. Como funciona (contrato)

**Chave de ativação** — `Base64(JSON UTF-8 compacto) + "." + Base64(assinatura RSA-2048/SHA-256/PKCS#1 v1.5)`:

```json
{"n":"Nome do cliente","m":"PX-0123456789ABCDEF","e":"2026-12-26T12:00:00.000Z"}
```

- `n` = nome; `m` = ID da máquina; `e` = expiração UTC.
- `days = 0` produz chave **perpétua**: o campo `e` é **omitido** (mesmo formato de `gerar-licenca.ps1`).
- A assinatura cobre exatamente os bytes do JSON, não o texto Base64.

**Ticket offline** — mesmo formato, assinado com a **mesma chave privada**:

```json
{"m":"PX-0123456789ABCDEF","e":"2026-12-26T12:00:00.000Z","t":"2026-11-26T12:00:00.000Z","g":"2026-12-03T12:00:00.000Z"}
```

- `t` = hora do servidor; `g = t + 7 dias`.
- Para licença perpétua, `e` vem `null` (o app deve tratar como sem vencimento; é compatível com o `Verify` atual, que só lê `e` quando é string).
- O ticket é devolvido somente em validações bem-sucedidas.

**Contagem de uso:** cada validação com `ok` atualiza `last_seen_utc`, mas `usage_count` só aumenta quando
`now - last_counted_utc >= 15 minutos`; ao incrementar, `last_counted_utc` recebe `now`. A regra fica na RPC
`px_registrar_validacao`, com `FOR UPDATE` na licença para evitar corrida no limite de ativações.

## 2. Decisões tomadas

| Ponto | Decisão |
|---|---|
| Dono da licença | `issued_by` identifica o **vendedor** (base do painel e da RLS); `owner_id` é o vínculo opcional com a **conta do cliente**, usado no SELECT do cliente. Ambos estão documentados no `schema.sql`. |
| Autenticação das funções de vendedor | Verificação **manual do JWT** com `GET /auth/v1/user` (GoTrue), usando o token do chamador em `Authorization` e a `service_role` key como `apikey`. Depois conferimos `profiles.role = 'seller'`. Sem dependências `npm:`, menos coisas para quebrar no deploy. |
| `service_role` | Usado apenas dentro das Edge Functions. O cliente nunca o recebe. RLS está ligada nas quatro tabelas; não existem políticas de INSERT/UPDATE/DELETE para `anon`/`authenticated`. |
| Limite de ativações | 1 ativação ativa por licença (padrão). A transição para outro PC é feita por `reset_activation`. |
| Chaves antigas (emitidas pelo painel local) | Continuam valendo online pela assinatura, mesmo sem linha no banco; por não terem registro, não entram na contagem de uso nem podem ser revogadas até serem reemitidas. |
| `daysRemaining` | `-1` significa **perpétua**; casos com prazo usam dias inteiros arredondados para cima, nunca negativos. |
| Validade assinada | `signed_expires_utc` guarda o `e` original da emissão e nunca é alterado por encurtamentos; nulo = perpétua. A migration `migrations\20261129_signed_expiry.sql` faz o backfill a partir de `expires_utc`. |
| Status HTTP | `validar-chave` responde **200** para reasons de negócio (`invalid_signature`, `machine_mismatch`, `expired`, `revoked`, `activation_limit`); erros de transporte/configuração usam 4xx/5xx. As funções de vendedor usam 401/403/404/409/500 com `{ ok:false, reason }`. |
| Verificação do JWT do app | `validar-chave` **não** usa JWT: exige header `x-worker-secret` igual a `WORKER_SECRET`. Por isso ela precisa ser deployada com `--no-verify-jwt`. |
| Logs | Nenhum `console.log` com chave, hash completo ou token. Erros genéricos, sem vazar segredo. |

## 3. Criar o projeto e aplicar o schema

```powershell
supabase login
supabase link --project-ref <REF_DO_PROJETO>
# Aplique o schema no SQL Editor do painel, ou:
psql "<STRING_DE_CONEXAO>" -f .\supabase\schema.sql
```

O script é idempotente (`create ... if not exists` e `drop policy if exists`). Ele cria:

- `profiles`, `licenses`, `activations`, `audit` (todas com RLS);
- índices em `key_hash`, `machine_id`, `license_id` e afins;
- a RPC atômica `px_registrar_validacao`, executável somente por `service_role`.

Depois, aplique `migrations\20261129_signed_expiry.sql` para acrescentar `signed_expires_utc` (sem `not null`,
pois perpétua usa nulo) e fazer o backfill a partir de `expires_utc`. Aplique a migration antes de publicar as
Edge Functions que gravam e conferem a coluna.

## 4. Converter a chave e configurar segredos

Na raiz do repositório, converta o XML do .NET para PEM:

```powershell
powershell -ExecutionPolicy Bypass -File .\converter-chave-servidor.ps1
```

Saídas padrão: `licenca-privada.pem` (PKCS#8) e `licenca-publica.pem` (SPKI), ambas UTF-8 sem BOM e com ACL restrita quando o Windows permitir. O conversor não imprime o conteúdo das chaves e não gera chave nova. Para caminhos fora do repo:

```powershell
powershell -ExecutionPolicy Bypass -File .\converter-chave-servidor.ps1 `
  -Out C:\segredos\licenca-privada.pem -PublicOut C:\segredos\licenca-publica.pem
```

Configure os cinco segredos (o comando abaixo lê os arquivos; não imprime o conteúdo):

```powershell
supabase secrets set `
  LICENSE_PRIVATE_PEM="$(Get-Content -Raw .\licenca-privada.pem)" `
  LICENSE_PUBLIC_PEM="$(Get-Content -Raw .\licenca-publica.pem)" `
  WORKER_SECRET="<SEGREDO_DO_WORKER>" `
  SUPABASE_URL="https://<REF>.supabase.co" `
  SUPABASE_SERVICE_ROLE_KEY="<SERVICE_ROLE_DO_PROJETO>"
```

- `LICENSE_PRIVATE_PEM` — assina chaves e tickets (**nunca** no app/repo).
- `LICENSE_PUBLIC_PEM` — verifica a assinatura da chave recebida.
- `WORKER_SECRET` — compartilhado apenas com o Worker que chama `validar-chave`.
- `SUPABASE_URL` e `SUPABASE_SERVICE_ROLE_KEY` — acesso servidor ao Auth e ao PostgREST.
- `MFA_REQUIRED` — **obrigatório**: defina `true` para exigir `aal2` em `emitir-chave`, `painel-dados` e
  `administrar`. Se estiver ausente ou diferente de `true`, essas funções respondem `503 server_misconfigured`
  (fail-closed) em vez de aceitar uma sessão `aal1`. Inscreva o autenticador no painel (botão **2FA**) **antes**
  de configurar o segredo, para não trancar o vendedor.

Se precisar trocar a privada, use `supabase secrets unset` + `set` e faça o deploy novamente; as Edge Functions cacheiam a `CryptoKey` por instância, então um redeploy encerra o cache antigo.

A mesma regra vale para `PAGBANK_TOKEN`, `EMAIL_API_KEY` e `EMAIL_FROM`: `loja-api` e `webhook-pagbank` leem esses valores na inicialização. Depois de substituir a linha no arquivo local, rode `configurar-loja.ps1` de novo para sincronizar os segredos e publicar as funções.

## 5. Criar o primeiro seller

Crie o usuário no Supabase Auth (painel ou CLI) e depois vincule o perfil no SQL Editor:

```sql
insert into public.profiles (user_id, display_name, role)
select id, 'Vendedor principal', 'seller'
from auth.users
where email = 'vendedor@exemplo.com'
on conflict (user_id) do update set role = 'seller', display_name = excluded.display_name;
```

Somente `role = 'seller'` consegue emitir, revogar, transferir ativação e consultar o painel. O painel permite inscrever
um autenticador TOTP (botão **2FA**); depois da inscrição a sessão passa a `aal2`. Para exigir o segundo fator também
em chamadas diretas às funções, `MFA_REQUIRED=true` é obrigatório (veja acima).

## 6. Deploy

```powershell
#Esta é a única função sem JWT: o Worker se autentica por x-worker-secret.
supabase functions deploy validar-chave --no-verify-jwt

supabase functions deploy emitir-chave
supabase functions deploy administrar
supabase functions deploy painel-dados

# Loja PagBank (sem JWT: loja-api exige x-worker-secret; webhook exige x-authenticity-token)
supabase functions deploy loja-api --no-verify-jwt
supabase functions deploy webhook-pagbank --no-verify-jwt
```

### Loja PagBank + Pix

1. Aplique `migrations\20261127000000_pagbank_loja.sql` no SQL Editor (cria `store_orders` com RLS).
2. Copie `pagbank-loja.env.example` para `%LOCALAPPDATA%\PurgeX-segredos\pagbank-loja.env` e preencha **localmente**:
   `PAGBANK_TOKEN`, `EMAIL_API_KEY`, `EMAIL_FROM`, `PAGBANK_BASE_URL` e os três `PLAN_*_CENTS`. `PAGBANK_BASE_URL`
   é obrigatório: não há default sandbox e criar cobrança sem ele falha com `500 server_misconfigured`.
   `STORE_SELLER_ID` é opcional; ausente, as chaves da loja vão para o vendedor mais antigo (`created_at`).
   Nunca cole esses valores no chat nem os salve no repositório.
3. Na raiz do repositório, rode `powershell -ExecutionPolicy Bypass -File .\configurar-loja.ps1`. Ele envia os segredos
   com `supabase secrets set --env-file` e publica as duas funções; nenhum valor é exibido.
4. Para fazer tudo de uma vez (migration + segredos + funções + Worker + verificação dos endpoints), use
   `powershell -ExecutionPolicy Bypass -File .\implantar-loja.ps1`. Ele lê os tokens renovados de
   `%LOCALAPPDATA%\PurgeX-segredos\supabase-token.txt` e `cloudflare-token.txt` sem exibi-los. Para gravar qualquer um
   desses valores sem mostrar na tela, copie o valor e use `definir-segredo-local.ps1 -Name NOME` (aceita também
   `SUPABASE_TOKEN` e `CLOUDFLARE_TOKEN`).
5. Configure o webhook PagBank para `https://<REF>.supabase.co/functions/v1/webhook-pagbank`. A URL também é enviada
   automaticamente em `notification_urls` da cobrança.

O webhook normaliza `amount.value` (reais com decimal são ×100; inteiro já é centavos) e exige moeda `BRL` quando o
campo existir. A emissão passa por uma reserva atômica `WAITING -> ISSUED`: notificações duplicadas/concorrentes
recebem `200` e não geram segunda chave. Falhas de auditoria nunca transformam a emissão em `500`.

**Se o pedido ficar `EMAIL_FAILED`:** a chave já foi emitida, mas o banco guarda só o hash; o webhook não consegue reenviar
o código em claro. Confira se `EMAIL_FROM` é um domínio verificado no Resend (em sandbox use `onboarding@resend.dev`) e se
o destinatário é permitido. Se ainda falhar, emita uma chave nova pelo painel e envie manualmente ao cliente.

`_shared\loja.ts` concentra assinatura da chave, leitura de planos, acesso ao banco e envio de e-mail. Ele não é uma
Edge Function e nunca é servido ao navegador.

Para testar localmente:

```powershell
supabase functions serve validar-chave --no-verify-jwt --env-file .\supabase\.env.local
```

## 7. Exemplos de teste

Substitua os marcadores entre `<...>`. Nenhum valor real de segredo aparece aqui.

**Emitir** (JWT de seller):

```powershell
curl -X POST "https://<REF>.supabase.co/functions/v1/emitir-chave" `
  -H "Authorization: Bearer <JWT_SELLER>" -H "Content-Type: application/json" `
  -d '{"name":"Cliente teste","machineId":"PX-0123456789ABCDEF","days":30,"note":"venda 01"}'
# -> {"id":"...","code":"<base64>.<base64>","expiresUtc":"..."}
# O "code" aparece só aqui: copie e envie ao cliente. Guarde só o id/key_hash.
```

**Validar** (chamada do Worker; sem JWT):

```powershell
curl -X POST "https://<REF>.supabase.co/functions/v1/validar-chave" `
  -H "x-worker-secret: <WORKER_SECRET>" -H "Content-Type: application/json" `
  -d '{"code":"<base64>.<base64>","machineId":"PX-0123456789ABCDEF","appVersion":"0.73.0"}'
```

Resposta de sucesso:

```json
{
  "ok": true,
  "reason": "ok",
  "name": "Cliente teste",
  "expiresUtc": "2026-12-26T12:00:00.000Z",
  "daysRemaining": 30,
  "serverUtc": "2026-11-26T12:00:00.000Z",
  "offlineTicket": "<base64>.<base64>",
  "usageCount": 1
}
```

Repetindo a chamada em menos de 15 minutos, `usageCount` continua `1` e `last_seen_utc` avança.
Na segunda máquina, a resposta é `{"ok":false,"reason":"activation_limit",...}` com HTTP 200.

**Administrar:**

```powershell
# Revogar por id
curl -X POST "https://<REF>.supabase.co/functions/v1/administrar" `
  -H "Authorization: Bearer <JWT_SELLER>" -H "Content-Type: application/json" `
  -d '{"action":"revoke","licenseId":"<UUID>","reason":"estorno"}'

# Revogar por hash (64 hex)
curl -X POST "https://<REF>.supabase.co/functions/v1/administrar" `
  -H "Authorization: Bearer <JWT_SELLER>" -H "Content-Type: application/json" `
  -d '{"action":"revoke","keyHash":"<SHA256_HEX>","reason":"chargeback"}'

# Transferir: libera uma máquina específica (ou todas se machineId for omitido)
curl -X POST "https://<REF>.supabase.co/functions/v1/administrar" `
  -H "Authorization: Bearer <JWT_SELLER>" -H "Content-Type: application/json" `
  -d '{"action":"reset_activation","licenseId":"<UUID>","machineId":"PX-0123456789ABCDEF"}'
```

Em `update`, `expiresUtc` só pode **encurtar** a validade: o teto é `signed_expires_utc` (a validade original
assinada na emissão), não a data atual do banco — assim um encurtamento anterior não pode ser desfeito aos poucos.
Tentar estender responde `400 expiry_beyond_signed`. Enviar `null` (ou `""`) restaura `expires_utc` para
`signed_expires_utc`, voltando a valer o `e` da chave assinada; se a licença for perpétua (`signed_expires_utc`
nulo), volta a ser perpétua. Nesse caso, sem data original assinada, qualquer data informada é rejeitada.
`reset_activation` também zera `usage_count` e `last_counted_utc` da máquina liberada, para a próxima ativação
recomeçar do zero. Falhas de auditoria não anulam a ação principal nem geram `500`.

**Painel:**

```powershell
curl "https://<REF>.supabase.co/functions/v1/painel-dados" -H "Authorization: Bearer <JWT_SELLER>"
```

A função também aceita `POST`, porque `supabase.functions.invoke()` do painel web usa POST por padrão.

```json
{
  "ok": true,
  "licenses": [
    {
      "id": "<UUID>",
      "key_hash_prefix": "<12 primeiros hex>",
      "holder_name": "Cliente teste",
      "machine_id": "PX-0123456789ABCDEF",
      "expires_utc": "2026-12-26T12:00:00.000Z",
      "issued_at": "2026-11-26T12:00:00.000Z",
      "note": "venda 01",
      "revoked_at": null,
      "revoked_reason": null,
      "activations": [
        {
          "machine_id": "PX-0123456789ABCDEF",
          "usage_count": 1,
          "first_seen_utc": "2026-11-26T12:00:00.000Z",
          "last_seen_utc": "2026-11-26T12:00:00.000Z",
          "last_counted_utc": "2026-11-26T12:00:00.000Z",
          "active": true
        }
      ]
    }
  ]
}
```

`reason` de `validar-chave`: `ok`, `invalid_signature`, `machine_mismatch`, `expired`, `revoked`, `activation_limit`.
Para problemas de pedido/servidor: `invalid_request`, `unauthorized`, `method_not_allowed`, `server_misconfigured`, `db_error`, `internal_error`.
