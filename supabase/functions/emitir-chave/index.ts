// PURGEX — emissão de chaves pelo vendedor.
// Exige JWT do Supabase Auth e profile role = 'seller'.
// A chave aparece uma única vez na resposta; no banco fica só o SHA-256.
// Deploy: supabase functions deploy emitir-chave

type Json = Record<string, any>;

const corsHeaders: Record<string, string> = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, apikey, content-type, x-client-info',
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
const privatePem = Deno.env.get('LICENSE_PRIVATE_PEM') ?? '';

function assertConfig(): void {
  if (!supabaseUrl || !serviceKey || !privatePem) {
    throw new HttpError(500, 'server_misconfigured');
  }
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

let cachedPrivate: Promise<CryptoKey> | null = null;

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

// MFA é obrigatório: configuração ausente é erro de servidor (fail-closed),
// nunca uma autorização implícita com sessão aal1.
function jwtAal(token: string): string {
  try {
    const segment = token.split('.')[1];
    if (!segment) return 'aal1';
    const claims = JSON.parse(atob(segment.replace(/-/g, '+').replace(/_/g, '/'))) as Json;
    return typeof claims.aal === 'string' ? claims.aal : 'aal1';
  } catch {
    return 'aal1';
  }
}

function requireMfa(token: string): void {
  if ((Deno.env.get('MFA_REQUIRED') ?? '').toLowerCase() !== 'true') {
    throw new HttpError(503, 'server_misconfigured');
  }
  if (jwtAal(token) !== 'aal2') throw new HttpError(403, 'mfa_required');
}

// Decisão: verificação manual do JWT chamando GET /auth/v1/user (GoTrue).
// O token do vendedor vai em Authorization; a service_role key, como apikey.
// Nenhuma chave de serviço sai do servidor e nenhuma lib npm é necessária.
async function requireSeller(req: Request): Promise<string> {
  const auth = req.headers.get('authorization') ?? '';
  const match = /^Bearer\s+(.+)$/i.exec(auth.trim());
  if (!match) throw new HttpError(401, 'unauthorized');
  const token = match[1].trim();

  let res: Response;
  try {
    res = await fetch(`${supabaseUrl}/auth/v1/user`, {
      headers: { Authorization: `Bearer ${token}`, apikey: serviceKey },
    });
  } catch {
    throw new HttpError(500, 'auth_unavailable');
  }
  if (!res.ok) throw new HttpError(401, 'unauthorized');

  let user: Json;
  try {
    user = await res.json() as Json;
  } catch {
    throw new HttpError(401, 'unauthorized');
  }
  const id = typeof user.id === 'string' ? user.id : '';
  if (!id) throw new HttpError(401, 'unauthorized');

  // O "aal" só é lido depois que o GoTrue confirmou a assinatura do token.
  requireMfa(token);

  const perfis = await db<Array<Json>>(
    `/rest/v1/profiles?select=role&user_id=eq.${encodeURIComponent(id)}&limit=1`,
  );
  if (perfis[0]?.role !== 'seller') throw new HttpError(403, 'forbidden');
  return id;
}

Deno.serve(async (req: Request): Promise<Response> => {
  if (req.method === 'OPTIONS') return new Response(null, { status: 204, headers: corsHeaders });

  try {
    assertConfig();
    if (req.method !== 'POST') throw new HttpError(405, 'method_not_allowed');
    const actor = await requireSeller(req);

    let body: Json;
    try {
      body = await req.json() as Json;
    } catch {
      throw new HttpError(400, 'invalid_request');
    }
    const name = typeof body.name === 'string' ? body.name.trim() : '';
    const machineId = typeof body.machineId === 'string' ? body.machineId.trim() : '';
    const note = typeof body.note === 'string' ? body.note.trim() : '';
    const days = body.days;

    if (!name || name.length > 200) throw new HttpError(400, 'invalid_request');
    if (!machineId || machineId.length > 128 || /[\r\n]/.test(machineId)) {
      throw new HttpError(400, 'invalid_request');
    }
    if (!Number.isInteger(days) || days < 0 || days > 3650) {
      throw new HttpError(400, 'invalid_request');
    }
    if (note.length > 1000) throw new HttpError(400, 'invalid_request');

    const now = new Date();
    const expires = days > 0 ? new Date(now.getTime() + days * 86_400_000) : null;
    // Valor único para expires_utc e signed_expires_utc: a validade original assinada.
    const expiresIso = expires ? expires.toISOString() : null;

    // Mesmo formato do gerador local: JSON compacto n/m/e, base64 . base64(assinatura).
    const payload: Json = { n: name, m: machineId };
    if (expiresIso) payload.e = expiresIso;
    const payloadBytes = new TextEncoder().encode(JSON.stringify(payload));
    const signature = new Uint8Array(
      await crypto.subtle.sign('RSASSA-PKCS1-v1_5', await getPrivateKey(), payloadBytes),
    );
    const code = `${bytesToBase64(payloadBytes)}.${bytesToBase64(signature)}`;
    const keyHash = await sha256Hex(code); // só o hash é persistido

    let id: string | null = null;
    try {
      const inseridos = await db<Array<Json>>('/rest/v1/licenses', {
        method: 'POST',
        headers: { Prefer: 'return=representation' },
        body: JSON.stringify({
          key_hash: keyHash,
          holder_name: name,
          machine_id: machineId,
          expires_utc: expiresIso,
          signed_expires_utc: expiresIso,
          issued_by: actor,
          note: note || null,
        }),
      });
      id = inseridos[0]?.id ?? null;
    } catch (err) {
      if (err instanceof HttpError && err.status === 409) {
        const existing = await db<Array<Json>>(
          `/rest/v1/licenses?select=id&key_hash=eq.${encodeURIComponent(keyHash)}&issued_by=eq.${encodeURIComponent(actor)}&limit=1`,
        );
        id = existing[0]?.id ?? null;
      } else {
        throw err;
      }
    }
    if (!id) throw new HttpError(500, 'db_error');

    try {
      await db('/rest/v1/audit', {
        method: 'POST',
        body: JSON.stringify({
          actor,
          action: 'issue',
          license_id: id,
          detail: { machine_id: machineId, days, key_hash_prefix: keyHash.slice(0, 12) },
        }),
      });
    } catch {
      // A chave já foi emitida e persistida: falha de auditoria não pode
      // transformar emissão bem-sucedida em 500 (o cliente tentaria de novo).
      console.error('audit_issue_failed');
    }

    return json({ id, code, expiresUtc: expiresIso });
  } catch (err) {
    const status = err instanceof HttpError ? err.status : 500;
    const reason = err instanceof HttpError ? err.reason : 'internal_error';
    // Nunca devolver o código, o hash completo, tokens ou detalhes de exceção.
    return json({ ok: false, reason }, status);
  }
});
