/**
 * PURGEX — Worker de licenças (Cloudflare Workers, ES module).
 *
 *Este arquivo é apenas um proxy público e controlado:
 *  - valida o formato do corpo e aplica rate limit por IP e por machineId;
 *  - repassa o corpo original para a Edge Function SUPABASE_VALIDATE_URL;
 *  - devolve o JSON recebido ao app, com CORS.
 *
 *O Worker NÃO verifica assinatura, NÃO guarda chave privada, NÃO escreve em banco
 *e NÃO registra logs com segredos, tokens ou código completo de licença.
 *A privada existe somente no Supabase (segredo da Edge Function).
 */

const LIMIT_PER_MINUTE = 30;
const LOJA_LIMIT_PER_MINUTE = 12; // loja pública tem limite próprio, separado do /v1/validate
const WINDOW_MS = 60_000;
const KV_TTL_SECONDS = 70; // cobre a janela com folga para relógios com pequeno desvio
// Limite em bytes, não em caracteres: acentos e emoji ocupam mais de 1 byte no corpo JSON.
const MAX_BODY_BYTES = 64 * 1024;
const bodyEncoder = new TextEncoder();
function bodyTooLarge(raw) {
  return !raw || bodyEncoder.encode(raw).byteLength > MAX_BODY_BYTES;
}

const CORS_HEADERS = Object.freeze({
  'access-control-allow-origin': '*',
  'access-control-allow-methods': 'GET, POST, OPTIONS',
  'access-control-allow-headers': 'content-type',
  'access-control-max-age': '86400',
});

// Usado apenas quando RATE_LIMIT_KV não está configurado.
// Em Workers cada isolado tem seu próprio Map, então o limite é best-effort nesse modo.
const memoryBuckets = new Map();

function utcNow() {
  return new Date().toISOString();
}

function json(body, status = 200, extraHeaders = {}) {
  return new Response(JSON.stringify(body), {
    status,
    headers: {
      'content-type': 'application/json; charset=utf-8',
      'cache-control': 'no-store',
      ...CORS_HEADERS,
      ...extraHeaders,
    },
  });
}

function preflight() {
  return new Response(null, { status: 204, headers: CORS_HEADERS });
}

function badRequest() {
  return json({ ok: false, reason: 'invalid_request' }, 400);
}

function methodNotAllowed(allow) {
  return json({ ok: false, reason: 'method_not_allowed', serverUtc: utcNow() }, 405, { allow });
}

function upstreamError() {
  return { ok: false, reason: 'upstream_error', serverUtc: utcNow() };
}

function clientIp(request) {
  // Somente o header injetado pela Cloudflare é confiável: x-forwarded-for pode
  // ser forjado pelo cliente e nunca deve decidir a cota de rate limit.
  const cfIp = request.headers.get('cf-connecting-ip');
  return cfIp ? cfIp.trim() : 'unknown';
}

function isHttpUrl(value) {
  if (typeof value !== 'string') return false;
  try {
    const url = new URL(value);
    return url.protocol === 'https:';
  } catch {
    return false;
  }
}

/** Valida tipos e devolve o corpo já interpretado (o texto original é repassado na íntegra). */
function readBody(raw) {
  let body;
  try {
    body = JSON.parse(raw);
  } catch {
    return null;
  }
  if (!body || typeof body !== 'object' || Array.isArray(body)) return null;
  if (typeof body.code !== 'string' || !body.code.trim() || body.code.length > 4096) return null;
  if (typeof body.machineId !== 'string' || !body.machineId.trim() || body.machineId.length > 128) return null;
  if (typeof body.appVersion !== 'string' || !body.appVersion.trim() || body.appVersion.length > 128) return null;
  return body;
}

function pruneMemory(now) {
  for (const [key, value] of memoryBuckets) {
    if (value.expiresAt <= now) memoryBuckets.delete(key);
  }
}

function memoryTake(key, limit) {
  const now = Date.now();
  if (memoryBuckets.size > 5000) pruneMemory(now);
  const current = memoryBuckets.get(key);
  if (!current || current.expiresAt <= now) {
    memoryBuckets.set(key, { count: 1, expiresAt: now + WINDOW_MS });
    return true;
  }
  if (current.count >= limit) return false;
  current.count += 1;
  return true;
}

async function kvTake(kv, key, limit) {
  const now = Date.now();
  const windowStart = Math.floor(now / WINDOW_MS) * WINDOW_MS;
  const stored = await kv.get(key, 'json');
  const valid =
    stored &&
    typeof stored === 'object' &&
    stored.windowStart === windowStart &&
    Number.isFinite(stored.count);
  const count = valid ? stored.count : 0;
  if (count >= limit) return false;
  await kv.put(key, JSON.stringify({ windowStart, count: count + 1 }), {
    expirationTtl: KV_TTL_SECONDS,
  });
  return true;
}

async function durableTake(env, key, limit) {
  const binding = env.RATE_LIMITER;
  const stub = binding.get(binding.idFromName(key));
  const response = await stub.fetch(`https://rate-limiter.internal/?limit=${limit}`);
  const result = await response.json();
  return result.allowed === true;
}

async function takeBucket(env, kind, id, limit = LIMIT_PER_MINUTE) {
  const key = `purgex:rl:${kind}:${id}`;
  // Durable Object: um isolado por chave, get+put serializados — contagem atômica.
  if (env && env.RATE_LIMITER && typeof env.RATE_LIMITER.idFromName === 'function') {
    try {
      return await durableTake(env, key, limit);
    } catch {
      // Sem DO disponível: cai para o KV distribuído e, por fim, para a memória.
    }
  }
  const kv = env && env.RATE_LIMIT_KV;
  if (kv && typeof kv.get === 'function' && typeof kv.put === 'function') {
    try {
      return await kvTake(kv, key, limit);
    } catch {
      // KV indisponível: degrade para o contador em memória desta isolado.
      return memoryTake(key, limit);
    }
  }
  return memoryTake(key, limit);
}

/** Não guarda o PX-ID em claro no KV: usa só um prefixo do hash SHA-256. */
async function machineBucket(machineId) {
  const normalized = machineId.trim().toLowerCase();
  try {
    const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(normalized));
    return Array.from(new Uint8Array(digest), (byte) => byte.toString(16).padStart(2, '0'))
      .join('')
      .slice(0, 32);
  } catch {
    return normalized.replace(/[^a-z0-9_-]/g, '_').slice(0, 64);
  }
}

async function enforceRateLimit(env, ip, machineId) {
  const machine = await machineBucket(machineId);
  // As duas contagens são independentes: exceder qualquer uma bloqueia a chamada.
  const [byIp, byMachine] = await Promise.all([
    takeBucket(env, 'ip', ip),
    takeBucket(env, 'machine', machine),
  ]);
  return byIp && byMachine;
}

/** Limite separado para a loja pública: não consome a cota das aberturas do app. */
async function enforceLojaRateLimit(env, ip) {
  return takeBucket(env, 'loja', ip, LOJA_LIMIT_PER_MINUTE);
}

/**
 * Turnstile é opt-in somente quando nada está configurado: sem chave pública e sem
 * segredo, o fluxo permanece idêntico ao anterior. Com o desafio ativo no cliente
 * (token enviado) ou a chave pública espelhada em TURNSTILE_SITE_KEY, a falta de
 * TURNSTILE_SECRET falha fechada. O segredo vai no corpo do siteverify, nunca na
 * URL ou em logs.
 */
async function verifyTurnstile(env, token, ip) {
  const secret = env && env.TURNSTILE_SECRET;
  const siteKey = env && env.TURNSTILE_SITE_KEY;
  const hasSecret = typeof secret === 'string' && !!secret.trim();
  const hasToken = typeof token === 'string' && !!token.trim();
  const hasSiteKey = (typeof siteKey === 'string' && !!siteKey.trim()) || hasToken;

  // Desligado de propósito: nem chave pública (cliente/Worker) nem segredo.
  if (!hasSiteKey && !hasSecret) return true;
  // Desafio ativo sem segredo configurado: nunca liberar a cobrança.
  if (!hasSecret) return false;
  if (!hasToken) return false;

  const controller = new AbortController();
  const timer = setTimeout(() => controller.abort(), 5000);
  try {
    const form = new URLSearchParams({ secret, response: token.trim() });
    if (ip && ip !== 'unknown') form.set('remoteip', ip);
    const response = await fetch('https://challenges.cloudflare.com/turnstile/v0/siteverify', {
      method: 'POST',
      body: form,
      signal: controller.signal,
    });
    const result = await response.json();
    return response.ok && Boolean(result && result.success === true);
  } catch {
    return false; // desafio habilitado => falha fechada
  } finally {
    clearTimeout(timer);
  }
}

async function callSupabase(rawBody, env, url = env.SUPABASE_VALIDATE_URL) {
  const response = await fetch(url, {
    method: 'POST',
    headers: {
      'content-type': 'application/json',
      'x-worker-secret': env.WORKER_SECRET,
    },
    signal: AbortSignal.timeout(8000), // nunca deixa o cliente esperando sem limite
    body: rawBody, // exatamente o corpo recebido do app
  });

  let payload;
  try {
    payload = await response.json();
  } catch {
    return json(upstreamError(), 502);
  }
  if (!payload || typeof payload !== 'object' || Array.isArray(payload)) {
    return json(upstreamError(), 502);
  }
  if (payload.reason === 'rate_limited') return json(payload, 429);
  // Não devolve stack trace nem detalhes internos de falhas 5xx do Supabase.
  if (!response.ok && response.status >= 500) return json(upstreamError(), 502);
  return json(payload, response.ok ? 200 : response.status);
}

/**
 * Contador atômico de janela fixa. Cada chave (IP, máquina ou loja) vira um
 * Durable Object distinto; como um DO processa uma requisição por vez, não há
 * corrida entre `get` e `put`. O alarme só limpa a chave — nenhum segredo é
 * guardado aqui.
 */
export class RateLimiter {
  constructor(state) {
    this.state = state;
  }

  async fetch(request) {
    const url = new URL(request.url);
    const requested = Number(url.searchParams.get('limit'));
    const limit = Number.isFinite(requested) && requested > 0
      ? Math.min(Math.floor(requested), 10_000)
      : LIMIT_PER_MINUTE;

    const now = Date.now();
    const windowStart = Math.floor(now / WINDOW_MS) * WINDOW_MS;
    const stored = await this.state.storage.get('bucket');
    const valid = stored && stored.windowStart === windowStart && Number.isFinite(stored.count);

    if (valid && stored.count >= limit) return json({ allowed: false });

    await this.state.storage.put('bucket', {
      windowStart,
      count: valid ? stored.count + 1 : 1,
    });
    await this.state.storage.setAlarm(now + KV_TTL_SECONDS * 1000);
    return json({ allowed: true });
  }

  async alarm() {
    await this.state.storage.delete('bucket');
  }
}

export default {
  async fetch(request, env, ctx) {
    // ctx fica reservado para trabalhos em segundo plano; nada é assíncrono após a resposta.
    void ctx;

    if (request.method === 'OPTIONS') return preflight();

    let pathname;
    try {
      pathname = new URL(request.url).pathname;
    } catch {
      return json({ ok: false, reason: 'not_found', serverUtc: utcNow() }, 404);
    }

    if (pathname === '/v1/health') {
      if (request.method !== 'GET') return methodNotAllowed('GET, OPTIONS');
      return json({ ok: true, service: 'purgex-license' });
    }

    if (pathname === '/v1/time') {
      if (request.method !== 'GET') return methodNotAllowed('GET, OPTIONS');
      return json({ utc: utcNow() });
    }

    if (pathname === '/v1/validate') {
      if (request.method !== 'POST') return methodNotAllowed('POST, OPTIONS');

      if (
        !isHttpUrl(env && env.SUPABASE_VALIDATE_URL) ||
        typeof (env && env.WORKER_SECRET) !== 'string' ||
        !env.WORKER_SECRET
      ) {
        return json({ ok: false, reason: 'service_unavailable', serverUtc: utcNow() }, 503);
      }

      let rawBody;
      try {
        rawBody = await request.text();
      } catch {
        return badRequest();
      }
      // Limite antes do tamanho/shape: até corpo malformado consome cota. O
      // machineId é lido de forma leve só para a chave; a validação real vem depois.
      const machineMatch = rawBody.match(/"machineId"\s*:\s*"([^"]{1,128})"/);
      const machineId = machineMatch ? machineMatch[1] : 'unknown-machine';
      if (!(await enforceRateLimit(env, clientIp(request), machineId))) {
        return json({ ok: false, reason: 'rate_limited', serverUtc: utcNow() }, 429);
      }

      if (bodyTooLarge(rawBody)) return badRequest();

      const body = readBody(rawBody);
      if (!body) return badRequest();

      try {
        return await callSupabase(rawBody, env);
      } catch {
        return json(upstreamError(), 502);
      }
    }

    if (pathname === '/v1/loja') {
      if (request.method !== 'POST') return methodNotAllowed('POST, OPTIONS');

      if (
        !isHttpUrl(env && env.SUPABASE_LOJA_URL) ||
        typeof (env && env.WORKER_SECRET) !== 'string' ||
        !env.WORKER_SECRET
      ) {
        return json({ ok: false, reason: 'service_unavailable', serverUtc: utcNow() }, 503);
      }

      let rawBody;
      try {
        rawBody = await request.text();
      } catch {
        return badRequest();
      }
      // Cota primeiro: corpo inválido também consome, e o Turnstile (mais caro)
      // só roda depois que o formato básico passa.
      if (!(await enforceLojaRateLimit(env, clientIp(request)))) {
        return json({ ok: false, reason: 'rate_limited', serverUtc: utcNow() }, 429);
      }

      if (bodyTooLarge(rawBody)) return badRequest();

      let shape;
      try {
        shape = JSON.parse(rawBody);
      } catch {
        return badRequest();
      }
      if (!shape || typeof shape !== 'object' || Array.isArray(shape) || typeof shape.action !== 'string') {
        return badRequest();
      }
      if (!['planos', 'criar', 'status', 'revelar', 'reveal'].includes(shape.action)) return badRequest();

      if (shape.action === 'criar') {
        const emailOk =
          typeof shape.email === 'string' &&
          shape.email.length <= 254 &&
          /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(shape.email);
        const machineOk = typeof shape.machineId === 'string' && /^PX-[A-Z0-9]{6,64}$/.test(shape.machineId);
        const taxDigits = typeof shape.taxId === 'string' ? shape.taxId.replace(/\D/g, '') : '';
        const taxOk = /^(\d{11}|\d{14})$/.test(taxDigits);
        // badRequest() devolve 400 invalid_request (equivalente a HttpError(400)).
        if (!emailOk || !machineOk || !taxOk) return badRequest();

        if (!(await verifyTurnstile(env, shape.turnstileToken, clientIp(request)))) {
          return json({ ok: false, reason: 'challenge_failed', serverUtc: utcNow() }, 400);
        }
      }

      try {
        return await callSupabase(rawBody, env, env.SUPABASE_LOJA_URL);
      } catch {
        return json(upstreamError(), 502);
      }
    }

    return json({ ok: false, reason: 'not_found', serverUtc: utcNow() }, 404);
  },
};
