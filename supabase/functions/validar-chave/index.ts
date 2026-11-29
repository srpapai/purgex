// PURGEX — validação online de chaves.
// Chamada pelo Worker com header x-worker-secret; NÃO usa JWT do usuário.
// A hora de referência é sempre new Date() do servidor.
// Deploy: supabase functions deploy validar-chave --no-verify-jwt

type Json = Record<string, any>;

const corsHeaders: Record<string, string> = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, apikey, content-type, x-client-info, x-worker-secret',
  'Access-Control-Allow-Methods': 'POST, OPTIONS',
};

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { ...corsHeaders, 'Content-Type': 'application/json; charset=utf-8' },
  });
}

class HttpError extends Error {
  constructor(readonly status: number, readonly reason: string) {
    super(reason);
  }
}

const supabaseUrl = (Deno.env.get('SUPABASE_URL') ?? '').replace(/\/+$/, '');
const serviceKey = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY') ?? '';
const workerSecret = Deno.env.get('WORKER_SECRET') ?? '';
const publicPem = Deno.env.get('LICENSE_PUBLIC_PEM') ?? '';
const privatePem = Deno.env.get('LICENSE_PRIVATE_PEM') ?? '';

function assertConfig(): void {
  if (!supabaseUrl || !serviceKey || !workerSecret || !publicPem || !privatePem) {
    throw new HttpError(500, 'server_misconfigured');
  }
}

function timingSafeEqual(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

function base64ToBytes(value: string): Uint8Array {
  const bin = atob(value);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out;
}

function bytesToBase64(bytes: Uint8Array): string {
  let bin = '';
  for (let i = 0; i < bytes.length; i += 8192) {
    bin += String.fromCharCode(...bytes.subarray(i, i + 8192));
  }
  return btoa(bin);
}

function pemToDer(pem: string, label: string): ArrayBuffer {
  const begin = `-----BEGIN ${label}-----`;
  const end = `-----END ${label}-----`;
  const start = pem.indexOf(begin);
  const finish = pem.indexOf(end, start + begin.length);
  if (start < 0 || finish < 0) throw new Error('pem_invalido');
  const body = pem.slice(start + begin.length, finish).replace(/\s+/g, '');
  const bin = atob(body);
  const out = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) out[i] = bin.charCodeAt(i);
  return out.buffer as ArrayBuffer;
}

let cachedPublic: Promise<CryptoKey> | null = null;
let cachedPrivate: Promise<CryptoKey> | null = null;

function getPublicKey(): Promise<CryptoKey> {
  if (!cachedPublic) {
    cachedPublic = crypto.subtle
      .importKey('spki', pemToDer(publicPem, 'PUBLIC KEY'), { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' }, false, ['verify'])
      .catch(() => {
        cachedPublic = null;
        throw new HttpError(500, 'server_misconfigured');
      });
  }
  return cachedPublic;
}

function getPrivateKey(): Promise<CryptoKey> {
  if (!cachedPrivate) {
    cachedPrivate = crypto.subtle
      .importKey('pkcs8', pemToDer(privatePem, 'PRIVATE KEY'), { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' }, false, ['sign'])
      .catch(() => {
        cachedPrivate = null;
        throw new HttpError(500, 'server_misconfigured');
      });
  }
  return cachedPrivate;
}

async function sha256Hex(text: string): Promise<string> {
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)));
  return Array.from(digest, (b) => b.toString(16).padStart(2, '0')).join('');
}

async function db<T = any>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('apikey', serviceKey);
  headers.set('Authorization', `Bearer ${serviceKey}`);
  headers.set('Content-Type', 'application/json');
  const res = await fetch(`${supabaseUrl}${path}`, { ...init, headers });
  if (!res.ok) throw new HttpError(res.status === 409 ? 409 : 500, 'db_error_' + res.status);
  const text = await res.text();
  return text ? JSON.parse(text) as T : (null as T);
}

function daysRemaining(expires: Date | null, now: Date): number {
  if (!expires) return -1; // -1 = perpétua (sem campo "e" na chave)
  return Math.max(0, Math.ceil((expires.getTime() - now.getTime()) / 86_400_000));
}

// Datas inválidas no banco não podem virar "expira em Nan". Retorna a mais cedo.
function minDate(...datas: Array<Date | null>): Date | null {
  const validas = datas.filter((d): d is Date => !!d && !Number.isNaN(d.getTime()));
  if (validas.length === 0) return null;
  return validas.reduce((a, b) => (a.getTime() <= b.getTime() ? a : b));
}

function failure(reason: string, now: Date, name: string | null = null, expires: Date | null = null): Response {
  return json({
    ok: false,
    reason,
    name,
    expiresUtc: expires ? expires.toISOString() : null,
    daysRemaining: daysRemaining(expires, now),
    serverUtc: now.toISOString(),
    offlineTicket: null,
    usageCount: 0,
  });
}

Deno.serve(async (req: Request): Promise<Response> => {
  const now = new Date();
  if (req.method === 'OPTIONS') return new Response(null, { status: 204, headers: corsHeaders });

  try {
    assertConfig();
    if (!timingSafeEqual(req.headers.get('x-worker-secret') ?? '', workerSecret)) {
      throw new HttpError(401, 'unauthorized');
    }
    if (req.method !== 'POST') throw new HttpError(405, 'method_not_allowed');

    let body: Json;
    try {
      body = await req.json() as Json;
    } catch {
      throw new HttpError(400, 'invalid_request');
    }
    const code = typeof body.code === 'string' ? body.code.trim() : '';
    const machineId = typeof body.machineId === 'string' ? body.machineId.trim() : '';
    // appVersion é aceito para compatibilidade, mas nunca decide a validade.
    if (!code || !machineId || code.length > 4096 || machineId.length > 128) {
      throw new HttpError(400, 'invalid_request');
    }

    // 1) Assinatura com a chave PÚBLICA: nada do payload é confiável antes disso.
    const parts = code.split('.');
    if (parts.length !== 2) return failure('invalid_signature', now);
    let payloadBytes: Uint8Array;
    let signature: Uint8Array;
    try {
      payloadBytes = base64ToBytes(parts[0]);
      signature = base64ToBytes(parts[1]);
    } catch {
      return failure('invalid_signature', now);
    }
    let assinaturaValida = false;
    try {
      assinaturaValida = await crypto.subtle.verify(
        'RSASSA-PKCS1-v1_5', await getPublicKey(), signature, payloadBytes,
      );
    } catch {
      return failure('invalid_signature', now);
    }
    if (!assinaturaValida) return failure('invalid_signature', now);

    let payload: Json;
    try {
      payload = JSON.parse(new TextDecoder().decode(payloadBytes)) as Json;
    } catch {
      return failure('invalid_signature', now);
    }
    const signedMachine = typeof payload.m === 'string' ? payload.m : '';
    const signedName = typeof payload.n === 'string' ? payload.n : '';
    if (!signedMachine) return failure('invalid_signature', now);

    // 2) Máquina (case-insensitive).
    if (signedMachine.toLowerCase() !== machineId.toLowerCase()) {
      return failure('machine_mismatch', now, signedName || null);
    }

    const signedExpiry = typeof payload.e === 'string' && !Number.isNaN(Date.parse(payload.e))
      ? new Date(payload.e)
      : null;

    // 3) Banco: revogação e dados oficiais da emissão.
    const keyHash = await sha256Hex(code);
    const rows = await db<Array<Json>>(
      `/rest/v1/licenses?select=id,holder_name,machine_id,expires_utc,signed_expires_utc,revoked_at&key_hash=eq.${encodeURIComponent(keyHash)}&limit=1`,
    );
    const license = rows[0] ?? null;

    if (license && typeof license.machine_id === 'string' && license.machine_id.toLowerCase() !== machineId.toLowerCase()) {
      return failure('machine_mismatch', now, signedName || null);
    }

    const name = typeof license?.holder_name === 'string' && license.holder_name
      ? license.holder_name
      : signedName;

    // Teto efetivo: a validade nunca pode passar do contrato assinado na emissão.
    // signed_expires_utc vem da migração 20261129 e é a validade original assinada;
    // expires_utc é a validade gravada, que pode ter sido estendida direto no banco.
    // Usamos o MENOR dos dois. signed_expires_utc nulo = sem teto assinado -> expires_utc.
    const expiresUtc = license?.expires_utc ? new Date(license.expires_utc) : null;
    const signedExpiresUtc = license?.signed_expires_utc ? new Date(license.signed_expires_utc) : null;
    // Sem linha no banco (chave antiga), o teto é o "e" da própria chave assinada.
    const expires = license
      ? (minDate(expiresUtc, signedExpiresUtc) ?? signedExpiry)
      : signedExpiry;

    // 4) Validade contra a hora do servidor (nunca a hora informada pelo cliente).
    if (expires && expires.getTime() < now.getTime()) {
      return failure('expired', now, name || null, expires);
    }
    if (license?.revoked_at) return failure('revoked', now, name || null, expires);

    // 5) Ativação + contagem de uso (máx. uma vez a cada 15 min) em uma RPC atômica.
    //    Chaves antigas, emitidas fora do painel, não têm linha no banco:
    //    continuam valendo pela assinatura, mas não entram na contagem.
    let usageCount = 0;
    if (license?.id) {
      // A contagem é auxiliar: um erro aqui NÃO pode impedir uma chave RSA-válida de abrir o app.
      try {
        const resultado = await db<Array<Json>>('/rest/v1/rpc/px_registrar_validacao', {
          method: 'POST',
          body: JSON.stringify({
            p_license_id: license.id,
            p_machine_id: machineId,
            p_now: now.toISOString(),
          }),
        });
        const linha = resultado[0];
        if (!linha || !linha.allowed) {
          if (linha?.reason === 'activation_limit') return failure('activation_limit', now, name || null, expires);
          // Sem resposta válida da RPC, seguimos sem contar — a validade vem da assinatura.
        } else {
          usageCount = typeof linha.usage_count === 'number' ? linha.usage_count : 0;
        }
      } catch {
        // RPC indisponível: manter usageCount = 0 e continuar.
      }
    }

    // 6) Ticket offline assinado com a MESMA privada. g = t + 7 dias.
    //    "e" é null quando a licença é perpétua (mesmo comportamento da chave).
    const ticketPayload: Json = {
      m: machineId,
      e: expires ? expires.toISOString() : null,
      t: now.toISOString(),
      g: new Date(now.getTime() + 7 * 86_400_000).toISOString(),
    };
    let offlineTicket: string | null = null;
    try {
      const ticketBytes = new TextEncoder().encode(JSON.stringify(ticketPayload));
      const ticketSig = new Uint8Array(
        await crypto.subtle.sign('RSASSA-PKCS1-v1_5', await getPrivateKey(), ticketBytes),
      );
      offlineTicket = `${bytesToBase64(ticketBytes)}.${bytesToBase64(ticketSig)}`;
    } catch {
      // Ticket offline é conveniência; a validação online já provou a licença.
    }

    return json({
      ok: true,
      reason: 'ok',
      name: name || '',
      expiresUtc: expires ? expires.toISOString() : null,
      daysRemaining: daysRemaining(expires, now),
      serverUtc: now.toISOString(),
      offlineTicket,
      usageCount,
    });
  } catch (err) {
    const status = err instanceof HttpError ? err.status : 500;
    const reason = err instanceof HttpError ? err.reason : 'internal_error';
    return json({
      ok: false,
      reason,
      name: null,
      expiresUtc: null,
      daysRemaining: -1,
      serverUtc: now.toISOString(),
      offlineTicket: null,
      usageCount: 0,
    }, status);
  }
});
