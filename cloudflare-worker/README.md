# PURGEX — Worker de licenças e painel do vendedor

Implantação atual: `https://purgex-license.lyon-alvarenga.workers.dev` (painel na raiz, API em `/v1/*`).

Esta pasta contém a camada pública de licenças do PURGEX:

- `index.js` — Cloudflare Worker (ES module): recebe a validação do app, aplica rate limit e repassa para o Supabase.
- `wrangler.toml.example` — modelo de configuração do Wrangler.
- `painel/index.html`, `painel/styles.css`, `painel/app.js` — painel web do vendedor, servido como arquivo estático.

## Como funciona

```
app PURGEX --POST /v1/validate--> Worker --fetch + x-worker-secret--> Edge Function validar-chave (Supabase)
                                      |                                  |
                                      <-------- JSON de resposta ---------
```

O Worker **não** verifica assinatura, **não** guarda a chave privada, **não** escreve no banco e **não** registra logs com
segredos, tokens ou código completo. A chave privada fica **somente no Supabase**, como segredo das Edge Functions;
o `service_role` também fica apenas no servidor. O front-end usa exclusivamente URL + chave **anon**.

## Deploy

1. Instale o Wrangler (se ainda não tiver): `npm install -g wrangler`.
2. Use o `wrangler.toml` desta pasta (ele já aponta para o projeto implantado) ou copie `wrangler.toml.example` para
   um projeto novo.
3. Confirme `SUPABASE_VALIDATE_URL` apontando para
   `https://<SEU-PROJETO>.supabase.co/functions/v1/validar-chave`.
4. O contador primário é um Durable Object (`RATE_LIMITER`, classe `RateLimiter`) por chave: contagem atômica. A
   migration `v1` em `wrangler.toml` cria a classe no primeiro deploy. O namespace `RATE_LIMIT_KV` segue como fallback
   distribuído; para um projeto novo, crie com `npx wrangler kv namespace create RATE_LIMIT_KV` e cole o `id`.
   Sem nenhum dos dois, o limite vale por isolado apenas (best-effort).
5. Envie o segredo compartilhado: `npx wrangler secret put WORKER_SECRET`. Use o mesmo valor configurado na Edge
   Function `validar-chave`. **Nunca** coloque esse valor em `[vars]`, no repositório ou no painel web.
6. Se o Turnstile da loja estiver ativo, espelhe a chave pública de `painel/loja/config.js` (`siteKey`) em
   `TURNSTILE_SITE_KEY` dentro de `[vars]` — é variável **pública** (não segredo), pode ficar em texto claro e cobre
   também chamadas diretas à API. Envie o segredo separadamente com `npx wrangler secret put TURNSTILE_SECRET`
   (nunca em `[vars]`). Sem o segredo, o Worker falha fechada em `criar`. Sem chave e sem segredo, o desafio fica
   desligado e a loja funciona como antes.
7. Confira `MFA_REQUIRED=true` nas Edge Functions do Supabase em produção (depois de inscrever o autenticador).
   Esse valor fica no Supabase, não no Worker nem no navegador.
8. Publique manualmente com `npx wrangler deploy`, executado nesta pasta. Os `.bat` de publicação do aplicativo
   .NET publicam apenas o app desktop: **não** implantam o Worker nem o painel web.

> Se o seu Wrangler der prioridade aos arquivos estáticos, descomente `run_worker_first = ["/v1/*"]` em `[assets]`
> para garantir que as rotas da API sejam sempre processadas pelo Worker.

Para desenvolvimento local: `npx wrangler dev`. O segredo pode ser passado em `.dev.vars` (arquivo local, não versionado).

## Endpoints

| Rota | Método | Resposta |
|---|---|---|
| `/v1/validate` | POST | Repassa o corpo para `validar-chave` e devolve o JSON recebido |
| `/v1/loja` | POST | Repassa planos, cobrança Pix e status para `loja-api` (limite próprio de 12/min) |
| `/v1/time` | GET | `{ "utc": "<ISO-8601>" }` |
| `/v1/health` | GET | `{ "ok": true, "service": "purgex-license" }` |
| `/v1/*` | OPTIONS | Pré-voo CORS (204) |

Corpo aceito em `/v1/validate`:

```json
{ "code": "<base64>.<base64>", "machineId": "PX-0123456789ABCDEF", "appVersion": "0.68.0" }
```

Os três campos são obrigatórios e devem ser strings não vazias. JSON malformado ou campo com tipo inválido recebe
`400` com `{ "ok": false, "reason": "invalid_request" }`. O texto original do corpo é repassado ao Supabase sem
reformatação, com os headers `content-type: application/json` e `x-worker-secret: <WORKER_SECRET>`.

Resposta esperada (campos repassados ao app):

```json
{
  "ok": true,
  "reason": "ok",
  "name": "Cliente",
  "expiresUtc": "2026-12-26T12:00:00Z",
  "daysRemaining": 30,
  "serverUtc": "2026-11-26T12:00:00Z",
  "offlineTicket": "<ticket assinado>",
  "usageCount": 1
}
```

`reason`: `ok`, `invalid_signature`, `machine_mismatch`, `expired`, `revoked`, `activation_limit`, `rate_limited`.
Falhas de configuração/redirecionamento usam `service_unavailable` (503) ou `upstream_error` (502), sempre sem
detalhes internos.

### Limite de uso

No máximo **30 chamadas `/v1/validate` por minuto**, contadas separadamente por IP (header `CF-Connecting-IP`) e por
`machineId` (armazenado no KV apenas como prefixo de hash SHA-256). Se qualquer uma das duas contagens exceder o limite,
a resposta é:

```json
{ "ok": false, "reason": "rate_limited", "serverUtc": "2026-11-26T12:00:00Z" }
```

As chaves do KV expiram automaticamente após 70 segundos. Nenhuma resposta é cacheada (`cache-control: no-store`).

A contagem primária é um Durable Object por chave: como um DO processa uma requisição por vez, `get` e `put` ficam
serializados e a janela é atômica. Sem o binding, o Worker cai para o KV (best-effort) e, por fim, para um `Map` por
isolado. O limite não é a única barreira — a assinatura e as regras da licença continuam no Supabase.

## Exemplos com curl

Substitua `SEU-WORKER.example.com` pelo domínio do seu Worker. Não cole uma chave real em comandos compartilhados.

```bash
curl https://SEU-WORKER.example.com/v1/health
curl https://SEU-WORKER.example.com/v1/time

curl -X POST https://SEU-WORKER.example.com/v1/validate \
  -H "content-type: application/json" \
  -d '{"code":"<base64>.<base64>","machineId":"PX-0123456789ABCDEF","appVersion":"0.73.0"}'

# Pré-voo CORS
curl -i -X OPTIONS https://SEU-WORKER.example.com/v1/validate \
  -H "origin: https://SEU-WORKER.example.com" \
  -H "access-control-request-method: POST"
```

## Painel do vendedor

Os arquivos em `painel/` são servidos pelo próprio Worker como assets estáticos na raiz do domínio (por exemplo,
`https://SEU-WORKER.example.com/`). O visual segue o padrão do aplicativo: fundo `#0C0C0C`, cartões `#1A1A1A`,
texto branco, texto secundário `#A8A8A8`, bordas `#5A5A5A`, fonte `Segoe UI` e o selo `PURGEX` acima do título.

Antes de publicar, edite o topo de `painel/app.js`:

```js
const SUPABASE_URL = 'https://SEU-PROJETO.supabase.co';
const SUPABASE_ANON_KEY = 'COLOQUE_AQUI_A_CHAVE_ANON_DO_SUPABASE';
```

A sessão é mantida em `localStorage` pelo Supabase JS (via CDN ESM). O painel chama:

- `supabase.functions.invoke('emitir-chave', { body: { name, machineId, days } })` — `days: 0` significa perpétua;
- `supabase.functions.invoke('painel-dados')` — chaves, ativações e contadores;
- `supabase.functions.invoke('administrar', { body: { action: 'revoke', licenseId, keyHash } })` — revogação;
- `supabase.functions.invoke('administrar', { body: { action: 'reset_activation', licenseId, machineId } })` — libera a máquina.

O cartão de login traz um bloco de marca com o logo oficial, o selo `PURGEXZERO` e a legenda “Área do vendedor”,
com brilho vermelho discreto e uma marca d'água do logo no painel lateral.

### Verificação em duas etapas (MFA)

Inscrição TOTP **opt-in**: o botão **2FA** no topo abre o QR Code; o vendedor confirma com um código de 6 dígitos e a
sessão passa a `aal2`. Com um fator inscrito, o login pede o código antes de abrir o painel. Sem fator, o fluxo continua
idêntico ao anterior. As Edge Functions `emitir-chave`, `painel-dados` e `administrar` só exigem `aal2` quando o segredo
`MFA_REQUIRED` for `true` — ligue isso **depois** de inscrever o autenticador, para não trancar o vendedor. Em produção
o fator já está inscrito e `MFA_REQUIRED=true`; o relógio do computador precisa estar sincronizado para gerar códigos
válidos. Nenhum segredo MFA entra no repositório, no Worker ou no navegador.

### Monitoramento

Além da emissão, o painel mostra:

- **Visão geral**: chaves emitidas, chaves ativas, máquinas ativas, aberturas registradas e última abertura;
- **Quem comprou**: cliente, prefixo da chave, máquina, data de emissão, validade, aberturas e situação;
- **Quem está ativo**: uma linha por máquina, com primeira ativação, última abertura, contador e botão **LIBERAR**;
- **Últimas aberturas**: as 10 validações mais recentes;
- **Busca**: filtra cliente, máquina ou prefixo da chave nas duas tabelas principais;
- **Exportar CSV**: cada uma das três tabelas tem seu botão; o arquivo sai do navegador com exatamente as linhas filtradas, BOM UTF-8, `;` como separador e células iniciadas por `= + - @` prefixadas com `'` para não virarem fórmula no Excel. Nenhuma chamada nova à API.

"Ativa" quer dizer licença válida e ativação liberada; `Ativa hoje` marca ativação com abertura nas últimas 24 horas.
O app só valida na abertura, então o painel não tem presença em tempo real. Nenhum dado de uso de páginas, arquivos ou
hardware é enviado — apenas o contador de aberturas já usado pela tranca.

O painel aceita os nomes de campos mais comuns (`code`/`key`, `usage_count`/`usageCount`, `revoked_at`/`revokedAt` etc.).
Se as Edge Functions usarem nomes diferentes, ajuste apenas os arrays de campos em `painel/app.js`. Erros 401/403 são
apresentados como "Sua sessão expirou. Entre novamente.". Não há `alert()`; o `window.confirm()` aparece apenas
nas duas decisões explícitas de emissão (gerar nova chave e revogar a chave antiga).

**Regra de segurança:** apenas URL e chave anon no navegador. Nunca coloque `service_role`, `WORKER_SECRET` ou a chave
privada em `painel/app.js`, em `wrangler.toml` ou em qualquer arquivo versionado.

## Loja pública (`/loja/`)

Os arquivos em `painel/loja/` são servidos como assets estáticos em `/loja/`. A página pede os planos, cria a cobrança
Pix e acompanha o status do pedido sempre por `/v1/loja` — não fala com o Supabase diretamente e não contém nenhuma
credencial. O Worker exige `SUPABASE_LOJA_URL` em `[vars]` e usa o mesmo `WORKER_SECRET` das outras rotas.

Corpos aceitos:

```json
{ "action": "planos" }
{ "action": "criar", "requestId": "<uuid>", "plan": "30", "name": "...", "taxId": "...", "email": "...", "machineId": "PX-..." }
{ "action": "status", "reference": "<uuid do pedido>" }
{ "action": "revelar", "reference": "<uuid do pedido>", "accessToken": "<token do pedido>" }
```

A resposta de `criar` traz o QR Code (`qrText` e `qrPngUrl`), o `reference` do pedido e um `accessToken` de acesso (guardar no cliente; o servidor guarda apenas hash SHA-256 em `store_orders.access_token_hash`). A chave também é enviada por e-mail pelo webhook do PagBank. Após confirmação (ISSUED/EMAIL_SENT/EMAIL_FAILED), a página pode chamar `revelar` com `reference + accessToken` para exibir a chave na tela; o `status` **nunca** retorna a chave. Limite: 12 chamadas por minuto por IP, em bucket separado do `/v1/validate`. Detalhes completos em `docs\ARQUITETURA-LICENCIAS.md`, seção 13.

Novo segredo de servidor (Supabase Edge Functions): `ORDER_TOKEN_ENC_KEY` — usado para derivar a chave AES-GCM que criptografa `license_code_enc` em `store_orders` (revelação segura na tela). Configure nas funções `loja-api` e `webhook-pagbank`; nunca exponha no Worker, no navegador ou em logs.

O desafio anti-bot do Turnstile também é **opt-in**: coloque a chave pública do site em `painel/loja/config.js`
(`window.PURGEX_TURNSTILE_SITE_KEY`) e o segredo no Worker com `npx wrangler secret put TURNSTILE_SECRET`. Com os dois
presentes, `/v1/loja` valida o token em `action === 'criar'` contra o `siteverify` da Cloudflare e devolve
`challenge_failed` (400) se falhar. Espelhe essa mesma chave pública em `TURNSTILE_SITE_KEY` em `[vars]` do Worker
(variável pública, não segredo) para detectar o desafio também em chamadas diretas à API. Sem chave **e** sem segredo o
desafio fica desligado e a loja funciona como antes; com o desafio ativo no cliente e sem `TURNSTILE_SECRET`, o Worker
falha fechada e recusa a criação da cobrança. O segredo nunca aparece no navegador, na URL ou em logs. Corrigido também o botão **GERAR COBRANÇA PIX**, que antes nascia
desabilitado e só era habilitado após carregar os planos; enquanto está desabilitado, exibe “Preencha os campos para
continuar.”.

A página também aceita `/loja/?ref=<uuid>`: a referência é validada no navegador (formato UUID) e a loja entra direto no cartão de acompanhamento; o status é consultado na hora e depois a cada 8 segundos. O botão **COPIAR LINK DE ACOMPANHAMENTO** guarda a URL com `?ref=`. Para isso, `status` passou a devolver `qrText`/`qrPngUrl` do pedido, então o QR reaparece em outro dispositivo; um `reference` inexistente devolve `not_found`. Nenhum dado do formulário (nome, CPF, e-mail) volta nessa rota.

`painel/robots.txt` e `painel/sitemap.xml` são servidos na raiz; o sitemap aponta somente para `/loja/`.
