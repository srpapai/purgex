# Desenho — licenças com Supabase Auth + Cloudflare

**Status: implementado, implantado em 26/11/2026, endurecido na v0.68.0, com loja PagBank/Pix na v0.69.0, visual refinado na v0.70.0, tema glassmorphism na v0.71.0, ajuste de cor do menu na v0.72.0 e tema escuro exclusivo na v0.73.0.** Nenhuma tranca, gate, `settings.json` ou
automação oficial foi alterado. A chave assinada continua sendo a credencial; o servidor entra como uma camada de
**controle** (revogação, limite de ativações, contagem de aberturas e hora confiável), não como substituto da assinatura.
A v0.68.0 separa "servidor respondeu não" de "servidor não respondeu": só o segundo caso usa o ticket offline.

**Implantação atual:** projeto Supabase `Otimizador Papai` (`glvldfmsbkroeqkeyrac`), 6 Edge Functions publicadas,
segredos configurados, Worker Cloudflare em `https://purgex-license.lyon-alvarenga.workers.dev` com rate limit no Durable
Object (`RATE_LIMITER`) e KV como fallback.
O modo online está ligado pelo arquivo `license-service.txt` ao lado do `PurgeX.exe`; sem esse arquivo o app volta a se
comportar exatamente como a v0.66.0.

## 1. Objetivo

Vender o PURGEX com prazo, mantendo a experiência atual sempre que possível:

- emitir chave sem digitar comando;
- revogar uma chave vendida e limitar quantas máquinas ela ativa;
- usar a hora do servidor contra ajustes do relógio do Windows;
- continuar abrindo o app sem internet por um período curto e definido;
- não transformar o PURGEX em telemetria: o único contato externo é o endpoint de licença.

## 2. Princípios

1. **A privada nunca sai do servidor.** Ela não vai para o `.exe`, para o navegador, para o repositório nem para o pacote.
   Hoje `licenca-privada.xml` está só no PC do vendedor e é ignorado pelo Git; neste modelo ele passa a viver em segredo.
2. **Compatibilidade.** O formato atual (`base64(JSON n/m/e) . base64(asserção RSA-2048/SHA-256/PKCS#1)`) permanece.
   Chaves já emitidas continuam valendo offline e também passam pela validação online.
3. **Offline com prazo, não offline eterno.** O app guarda um "ticket" assinado pelo servidor com data de expiração do
   acesso offline. Sem conexão, ele usa o ticket; passado o prazo, bloqueia com aviso claro.
4. **Sem servidor, nada muda.** Sem `license-service.txt`, a validação é a local da v0.66.0. Com servidor, a decisão do
   servidor prevalece: `429`, `5xx`, recusa ou JSON inválido bloqueiam. Apenas a ausência total de resposta HTTP (sem
   conexão) autoriza o ticket assinado, limitado por `g` e por `e`. Sem ticket salvo nesse caso, o app bloqueia.
5. **Nada de novo no automação.** Nenhum `x:Name`, `Tag`, `AutomationId`, gate, registry ou `settings.json` é alterado
   por este desenho; as 33 verificações oficiais continuam as mesmas.

## 3. Visão geral

```
 Vendedor --login(JWT)--> Supabase Edge Function /emitir-chave ---> chave assinada + hash no Postgres
 Vendedor --login(JWT)--> Supabase Edge Function /administrar ----> revogacao / transferencia

 Cliente --PX-ID--> app PURGEX --HTTPS--> Cloudflare Worker /v1/validate
                         ^                     |  rate limit + repasse com x-worker-secret
                         |                     v
                   ticket assinado <---- Supabase Edge Function /validar-chave
                                              |  verifica assinatura, DB e hora do servidor
                                              v
                                       Postgres (RLS, service_role só no servidor)
```

- **Supabase Auth**: conta do vendedor. O backend verifica `profiles.role = 'seller'`. O MFA é opt-in: com
  `MFA_REQUIRED=true` as Edge Functions exigem `aal2`; sem essa variável o fluxo continua como antes. Em produção o fator
  TOTP foi inscrito e verificado em 26/11/2026 e `MFA_REQUIRED=true` foi ativado: o login do vendedor agora pede o código
  de 6 dígitos e as Edge Functions `emitir-chave`, `painel-dados` e `administrar` exigem sessão `aal2`.
- **Supabase Postgres**: fonte da verdade de chaves, ativações e revogações, protegida por RLS.
- **Supabase Edge Functions**: emissão, administração e validação. **A privada existe apenas aqui**, como segredo.
- **Cloudflare Worker**: endpoint público, rate limit por IP/`PX-ID` e repasse para o Supabase. Não guarda a privada
  nem escreve no banco.
- **Turnstile**: implementado na loja e ligado para o domínio do Worker. O segredo fica só em `TURNSTILE_SECRET`;
  a chave pública em `cloudflare-worker\painel\loja\config.js`. Estados possíveis:

  | Site key em `config.js` | `TURNSTILE_SECRET` no Worker | Comportamento |
  | --- | --- | --- |
  | vazia | qualquer | sem script, sem widget; loja igual à versão anterior |
  | preenchida | ausente | widget aparece, mas o servidor aceita (`verifyTurnstile()` devolve `true`) |
  | preenchida | presente | `siteverify` obrigatório; sem token, resposta `challenge_failed` |

  O rate limit do Worker por IP e por `PX-ID` continua ativo, somado ao login do Supabase Auth no painel.

O app só fala com o Worker. Se o arquivo `license-service.txt` ao lado do `.exe` não existir, nada é enviado e o
comportamento continua exatamente o da v0.66.0 (validação local). A URL é opt-in, pelo mesmo padrão de `sem-update.txt`.

## 4. Supabase

### Tabelas (conceituais)

- `profiles` — `user_id` (FK Auth), `display_name`, `role` (`seller` | `customer`), `created_at`.
- `licenses` — `id`, `key_hash` (SHA-256 da chave, único), `holder_name`, `machine_id`, `expires_utc`,
  `issued_by`, `issued_at`, `note`, `revoked_at`, `revoked_reason`.
- `activations` — `license_id` (FK), `machine_id`, `first_seen_utc`, `last_seen_utc`, `last_counted_utc`,
  `usage_count`, `active`. Chave única em `(license_id, machine_id)`; uma linha por máquina.
- `audit` — `actor`, `action` (`issue`, `revoke`, `reset_activation`), `license_id`, `detail`, `at`.
  Sem chave completa nos logs, só prefixo do hash e ID.

### RLS

- Cliente: `SELECT` apenas em `licenses` ligadas ao seu `user_id` (ou nenhuma, se optarmos por login só do vendedor).
- Cliente: **nenhum** `INSERT/UPDATE/DELETE` direto. Emissão, revogação e ativação só por Edge Function com `service_role`.
- Vendedor: leitura e escrita nas próprias emissões; ações sensíveis (`revoke`, `reset_activation`) exigem
  `role = 'seller'`. Verificação de MFA recente ainda não é feita no backend.

### Auth

- Vendedor: e-mail fixo + senha e MFA (TOTP). Sem login por chave de acesso pública.
- Cliente: magic link, opcional. A ativação em si não depende de login — o `PX-ID` já amarra a máquina.

## 5. Cloudflare Worker

Rotas implementadas, todas HTTPS no domínio próprio:

| Rota | Quem chama | Finalidade |
|---|---|---|
| `POST /v1/validate` | app PURGEX | Aplica limite de requisições e repassa para a Edge Function `validar-chave` |
| `GET /v1/time` | app (somente diagnóstico) | Hora UTC do servidor |
| `GET /v1/health` | monitoramento | Disponibilidade do serviço |

Emissão, revogação e transferência ficam nas Edge Functions do Supabase (`emitir-chave`, `administrar`,
`painel-dados`), protegidas por JWT de vendedor. O Worker não escreve no banco e não conhece a privada.

Contrato de validação (exemplo):

```json
// pedido
{ "code": "<base64>.<base64>", "machineId": "PX-0123456789ABCDEF", "appVersion": "0.73.0" }

// resposta
{
  "ok": true,
  "reason": "ok",
  "name": "Cliente",
  "expiresUtc": "2026-12-26T12:00:00Z",
  "daysRemaining": 30,
  "serverUtc": "2026-11-26T12:00:00Z",
  "offlineTicket": "<base64 de JSON assinado>",
  "usageCount": 3
}
```

`reason`: `ok`, `invalid_signature`, `machine_mismatch`, `expired`, `revoked`, `activation_limit`, `rate_limited`,
`service_unavailable`, `server_unavailable`, `offline_unreachable`.

**Ticket offline**: JSON assinado com a mesma privada, contendo `m` (`PX-ID`), `e` (validade da chave),
`t` (hora do servidor) e `g` (limite até quando o acesso offline é aceito, ex.: 7 dias). Desde a v0.68.0, **tanto `e`
quanto `g` limitam o offline** — o app não usa mais só a graça. O formato é verificado com a chave pública embutida,
sem nova infraestrutura criptográfica no cliente.

O KV do Cloudflare é usado apenas para o limite de requisições por IP e por `PX-ID`. Revogação e uso são verificados
a cada chamada na Edge Function, que é a fonte da verdade.

### Contagem de uso

Cada abertura do app com licença válida gera uma chamada a `/v1/validate`. A Edge Function grava `last_seen_utc` sempre
e incrementa `usage_count` no máximo uma vez a cada 15 minutos por máquina (`now - last_counted_utc >= 15 min`).
Assim o número representa dias de uso efetivo sem inflar quando o usuário reabre o app várias vezes seguidas.
Aberturas sem conexão não entram na contagem — o ticket offline autoriza a abertura, mas não gera registro.

## 5.1 Painel web do vendedor

Arquivos em `cloudflare-worker\painel\`, servidos pelo próprio Worker como site estático. Visual idêntico ao app:
fundo `#0C0C0C`, cartões `#1A1A1A`, texto branco e secundário cinza, fonte `Segoe UI`, selo `PURGEX` acima do título.

- **Login**: e-mail + senha do Supabase Auth e opção de *magic link*. Apenas `SUPABASE_URL` e a chave `anon` aparecem
  no front-end; `service_role` e segredos ficam fora do navegador.
- **Emitir chave**: nome do cliente, ID da máquina, dias (0 = perpétua), código gerado e botão copiar.
- **Chaves emitidas**: cliente, máquina, validade, **aberturas** (`usage_count`), último uso, situação e botão revogar.
- Sessão expirada mostra mensagem discreta no próprio cartão; não há janelas de alerta do navegador.

## 6. O que mudou no app

(Implementado na v0.67.0, implantado em 26/11/2026 e endurecido na v0.68.0.)

- Nova classe de serviço de licença: tenta `POST /v1/validate` com timeout de 4 s; a checagem acontece na abertura,
  antes da janela principal, sem botão ou gate novo.
- Ordem na abertura:
  1. verificação local atual (assinatura + `PX-ID`), como hoje;
  2. se o servidor responde `ok`: salvar o ticket e usar `serverUtc` como hora efetiva;
  3. se o servidor responde `ok:false`, `429`, `5xx` ou JSON inválido: bloquear com o motivo e **não** usar ticket;
  4. se não há resposta HTTP: carregar o ticket salvo e usar `max(hora real, última vista, t do ticket)`;
  5. se passou de `e` ou `g`, ou não há ticket: bloquear com "Sem conexão e o prazo de validação offline terminou.
     Conecte-se para validar a licença.".
- Na ativação, com servidor configurado, a chave local só é gravada depois do `ok` do servidor. Sem resposta ou com
  erro do servidor, a ativação falha com aviso claro. O motivo da recusa também aparece na tela de ativação da abertura.
- Texto discreto na lateral, reaproveitando `LicenseStatusText`: `Válida até 26/12/2026 (faltam 30 dia(s)) · verificada online`.
  Nada de botão novo, nada de gate novo.
- **Nenhuma configuração local para estender a graça**: `g` e `e` vêm assinados no ticket, então editar `settings.json`
  não adianta.
- Testes puros novos para: decodificar ticket, escolher `max` das horas, mensagens de `reason`, expiração da graça e
  da validade do ticket, classificação de falha do servidor.
- Texto de privacidade no README: o único contato externo envia chave, `PX-ID`, versão e hora da abertura; o servidor
  registra só o contador de aberturas. Não há telemetria de páginas, ações, arquivos nem hardware além do `PX-ID`.

## 7. Anti-relógio

Hoje (v0.66.0): `license-clock.txt` guarda a maior data UTC vista localmente. Com o servidor:

```
efetiva = max(hora_real, license-clock.txt, ticket.t)
```

Como `t` vem dentro do ticket assinado, o usuário não consegue alterá-lo. Apagar os dois arquivos e ficar sem rede
faz o app bloquear — é a decisão correta. Adiantar o relógio continua sem benefício, porque a chave vence antes.
Desde a v0.68.0, o campo `e` do ticket também é aplicado: uma chave vencida não revive pela graça `g`.

A emissão nunca usa a hora informada pelo cliente: `expires_utc` é calculado no servidor.

## 8. Fluxos

**Emissão (vendedor):** login com MFA → painel web informa nome, `PX-ID`, dias e observação → Edge Function assina,
grava só o hash e metadados → mostra o código uma vez → vendedor envia ao cliente.

**Ativação (cliente):** o app mostra o `PX-ID` → o cliente cola a chave → validação local de assinatura → chamada ao
`/validate` → se `ok`, salvar `license.json` e o ticket; se não houver resposta ou se o servidor recusar, nada é salvo.

**Renovação:** emitir nova chave com mais dias e revogar a anterior. Mantém o histórico em `audit`.

**Revogação:** grava `revoked_at` no Postgres. A próxima resposta do servidor bloqueia; sem conexão, o ticket offline
continua aceito apenas até o menor entre `g` e `e` (prazo curto, documentado como limitação).

**Troca de PC:** política padrão de uma ativação ativa. O vendedor usa a Edge Function `administrar` com
`action: reset_activation` para liberar a anterior.

## 9. Segurança e limites reais

- **Vazamento da privada**: impossibilitado no cliente e no Worker; fica em segredo das Edge Functions. Ainda assim, prever rotação.
  Rotação exige publicar nova chave pública no app e aceitar as antigas por um tempo; para isso, novas chaves podem
  levar um campo `k` (id da chave) — o verificador atual ignora campos desconhecidos, então é compatível.
- **Patch no `.exe`**: qualquer checagem no cliente pode ser burlada. Servidor não resolve isso; o que ele entrega de
  verdade é revogação, limite de ativações e hora correta. Para revogação "real", o serviço teria que entregar algo
  útil (por exemplo, as próprias atualizações) — fora deste escopo.
- **Abuso do endpoint**: rate limit do Cloudflare por IP e por `PX-ID`, Turnstile no cadastro/painel, sem logs de chave
  completa.
- **RLS errado** é o risco mais provável: testar com usuário comum antes de publicar. `service_role` apenas no servidor.
- **Disponibilidade**: se o Worker responder `5xx`, o app bloqueia com aviso; somente sem resposta HTTP ele usa o ticket
  por até `min(g, e)`. Monitorar `/v1/health`.

## 10. Custos e operação

Supabase e Cloudflare têm planos gratuitos que atendem volume pequeno; domínio próprio é recomendável. Não fixar
valores ou limites exatos neste documento — confirmar no painel de cada serviço antes de decidir. O vendedor precisa
de uma conta Supabase, um Worker e um domínio; a chave privada é migrada uma vez e guardada também em backup offline.

## 11. Estado da implementação (v0.68.0)

- **Pronto e versionado:** `supabase\` (schema, RLS, Edge Functions), `cloudflare-worker\` (Worker, config e painel web
  no visual do app), `converter-chave-servidor.ps1`, `emitir-chaves.ps1/.bat`, `LicenseService.cs`, regras puras e testes.
- **Implantado em 26/11/2026:** schema aplicado, segredos configurados, 6 Edge Functions e o Worker publicados, Durable
  Object de rate limit ativo (KV como fallback) e usuário vendedor com `role = 'seller'`. O painel está na raiz do Worker.
- **Como ativar no app:** a URL do Worker vai em `license-service.txt` ao lado de `PurgeX.exe`. Sem esse arquivo, nada
  muda em relação à v0.66.0; com ele, a política endurecida da v0.68.0 passa a valer.

## 12. Decisões adotadas

- Cliente **não precisa** de login para ativar: basta `PX-ID` + chave. Login é para o painel do vendedor.
- Graça offline de **7 dias**, assinada no ticket e limitada também pela validade da chave.
- **1 ativação ativa por chave**, com liberação manual para transferência.
- Renovação gera chave nova; a antiga pode ser revogada manualmente.
- Painel local `emitir-chaves.ps1` permanece como fallback de emergência.
- **Venda:** provider escolhido é **PagBank**, com **Pix** como meio de pagamento. A loja e o webhook foram acrescentados
  na v0.69.0, sem alterar gates nem a tranca do app.
- **Em aberto (depende de você):** MFA do vendedor, domínio próprio e credenciais do PagBank guardadas em arquivo local
  (nunca no repositório, no Worker, no painel ou no chat).

## 13. Loja PagBank + Pix (v0.69.0)

### Fluxo

```
Cliente --> /loja/ (assets do Worker) --> POST /v1/loja --> loja-api (Supabase)
                                                             | cria pedido PIX no PagBank
                                                             v
                                                       store_orders (RLS, service_role)
PagBank --POST webhook (x-authenticity-token)--> webhook-pagbank (Supabase)
                                                             | assina chave com LICENSE_PRIVATE_PEM
                                                             v
                                                  licenses + e-mail (Resend) ao cliente
```

- **Planos:** 30, 90 e 365 dias. Preços em centavos vêm dos segredos `PLAN_30_CENTS`, `PLAN_90_CENTS` e
  `PLAN_365_CENTS`; a página só recebe os valores já convertidos pela `loja-api`.
- **Ambiente:** o código não "assume sandbox" — a trava é explícita no script. `configurar-loja.ps1` valida, antes de
  enviar qualquer segredo, que `PAGBANK_BASE_URL` aponte para `https://sandbox.api.pagseguro.com` e aborta com erro se
  apontar para outro host; a troca de ambiente só é permitida com o switch explícito `-Producao`. Isso evita que um
  arquivo local trocado gere cobranças reais por engano.
- **Migração suspensa (26/11/2026):** a troca de ambiente chegou a ser avaliada, mas **nada foi publicado**. A mudança
  fica aguardando a verificação do domínio `purgex.com.br` no Resend (registros DNS ainda `Pending`); até lá a loja
  continua em sandbox, protegida pela trava do script.
- **Dados coletados:** nome, CPF/CNPJ, e-mail e `PX-ID`. CPF/CNPJ não é gravado no banco; e-mail é guardado apenas para
  a entrega da chave. O QR Code e o código Copia e Cola ficam em `store_orders` para o cliente recuperar o pedido.
- **Idempotência:** a página gera um `requestId`; repetir o envio devolve a mesma cobrança, nunca uma segunda.
- **Webhook:** assinatura `SHA-256(token + payload cru)` comparada com `x-authenticity-token`. Só aceita `PAID` com o
  valor igual ao do plano. O código completo nunca é gravado — fica só `key_hash` em `licenses`.
- **E-mail:** Resend com `EMAIL_API_KEY` e `EMAIL_FROM`. Se o envio falhar, o pedido fica `EMAIL_FAILED`: a chave já
  existe, mas não pode ser reenviada em claro; o vendedor trata manualmente pelo painel.
- **Validação em sandbox (26/11/2026):** após a rotação do `PAGBANK_TOKEN`, ciclo completo repetido com webhook assinado
  aceito, chave emitida e pedido `EMAIL_SENT`. No sandbox o PagBank recusa comprador com o mesmo e-mail do merchant
  (`40002`), enquanto o Resend em modo de teste só entrega ao e-mail da conta — no teste, o e-mail do pedido foi ajustado
  para o destinatário aceito antes do webhook. Em produção, use um domínio verificado no Resend.
- **Segredos:** `PAGBANK_TOKEN`, `EMAIL_API_KEY`, `EMAIL_FROM`, `PLAN_*_CENTS` e `LICENSE_PRIVATE_PEM` existem só no
  Supabase. O utilitário `configurar-loja.ps1` lê um arquivo local em `%LOCALAPPDATA%\PurgeX-segredos\` e usa
  `supabase secrets set --env-file`; nada é impresso nem versionado.
- **Limite:** `/v1/loja` aceita 12 requisições por minuto por IP no Durable Object do Worker (KV como fallback), separado
  do limite de 30/min do app.
- **App:** link discreto “Pague com Pix” na tela de ativação aponta para `/loja/`. Sem `x:Name`, `Tag`, `AutomationId`,
  gate, registry ou `settings.json` novo.
