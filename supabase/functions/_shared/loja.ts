// PURGEX — helpers compartilhados da loja PagBank + Pix.
// Segredos ficam apenas nas Edge Functions (Supabase). Nada aqui é enviado ao navegador,
// ao Worker, ao repositório ou ao aplicativo.

export type Json = Record<string, any>;

export const corsHeaders: Record<string, string> = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers':
    'authorization, apikey, content-type, x-client-info, x-worker-secret, x-authenticity-token',
  'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
};

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { ...corsHeaders, 'Content-Type': 'application/json; charset=utf-8' },
  });
}

export class HttpError extends Error {
  constructor(readonly status: number, readonly reason: string) {
    super(reason);
  }
}

export const supabaseUrl = (Deno.env.get('SUPABASE_URL') ?? '').replace(/\/+$/, '');
export const serviceKey = Deno.env.get('SUPABASE_SERVICE_ROLE_KEY') ?? '';

export function assertConfig(names: string[]): void {
  for (const name of names) {
    if (!(Deno.env.get(name) ?? '')) throw new HttpError(500, 'server_misconfigured');
  }
  if (!supabaseUrl || !serviceKey) throw new HttpError(500, 'server_misconfigured');
}

export async function db<T = any>(path: string, init: RequestInit = {}): Promise<T> {
  const headers = new Headers(init.headers);
  headers.set('apikey', serviceKey);
  headers.set('Authorization', `Bearer ${serviceKey}`);
  headers.set('Content-Type', 'application/json');
  const res = await fetch(`${supabaseUrl}${path}`, { ...init, headers });
  if (!res.ok) throw new HttpError(res.status === 409 ? 409 : 500, 'db_error');
  // PostgREST responde 204 sem corpo quando a escrita usa Prefer: return=minimal.
  // Tentar res.json() nesse caso gerava 500 depois da emissão da chave e o webhook era reenviado.
  if (res.status === 204 || !(res.headers.get('content-type') ?? '').includes('application/json')) return [] as T;
  return await res.json() as T;
}

export function timingSafeEqual(a: string, b: string): boolean {
  if (a.length !== b.length) return false;
  let diff = 0;
  for (let i = 0; i < a.length; i++) diff |= a.charCodeAt(i) ^ b.charCodeAt(i);
  return diff === 0;
}

export async function sha256Hex(text: string): Promise<string> {
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text)));
  return Array.from(digest, (byte) => byte.toString(16).padStart(2, '0')).join('');
}

export function bytesToBase64(bytes: Uint8Array): string {
  let binary = '';
  for (let i = 0; i < bytes.length; i += 8192) {
    binary += String.fromCharCode(...bytes.subarray(i, i + 8192));
  }
  return btoa(binary);
}

export function pemToDer(pem: string, label: string): ArrayBuffer {
  const begin = `-----BEGIN ${label}-----`;
  const end = `-----END ${label}-----`;
  const start = pem.indexOf(begin);
  const finish = pem.indexOf(end, start + begin.length);
  if (start < 0 || finish < 0) throw new Error('pem_invalido');
  const body = pem.slice(start + begin.length, finish).replace(/\s+/g, '');
  const binary = atob(body);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return bytes.buffer as ArrayBuffer;
}

let cachedPrivate: Promise<CryptoKey> | null = null;

function getPrivateKey(): Promise<CryptoKey> {
  if (!cachedPrivate) {
    const pem = Deno.env.get('LICENSE_PRIVATE_PEM') ?? '';
    cachedPrivate = crypto.subtle
      .importKey('pkcs8', pemToDer(pem, 'PRIVATE KEY'), { name: 'RSASSA-PKCS1-v1_5', hash: 'SHA-256' }, false, ['sign'])
      .catch(() => {
        cachedPrivate = null;
        throw new HttpError(500, 'server_misconfigured');
      });
  }
  return cachedPrivate;
}

/** Mesmo formato do emissor local: base64(JSON n/m/e) . base64(assinatura RSA-2048/SHA-256). */
export async function signLicense(payload: Json): Promise<string> {
  const bytes = new TextEncoder().encode(JSON.stringify(payload));
  const signature = new Uint8Array(await crypto.subtle.sign('RSASSA-PKCS1-v1_5', await getPrivateKey(), bytes));
  return `${bytesToBase64(bytes)}.${bytesToBase64(signature)}`;
}

/** Vendedor de destino das emissões da loja: STORE_SELLER_ID se definido,
 * senão o vendedor mais antigo (ordem determinística por created_at). */
export async function getSellerId(): Promise<string | null> {
  const configured = (Deno.env.get('STORE_SELLER_ID') ?? '').trim();
  if (configured) return configured;
  const rows = await db<Array<Json>>(
    '/rest/v1/profiles?select=user_id&role=eq.seller&order=created_at.asc&limit=1',
  );
  const id = rows[0]?.user_id;
  return typeof id === 'string' && id ? id : null;
}

export function readPlans(): Record<string, { days: number; cents: number }> {
  const definitions = [
    { code: '30', days: 30, env: 'PLAN_30_CENTS' },
    { code: '90', days: 90, env: 'PLAN_90_CENTS' },
    { code: '365', days: 365, env: 'PLAN_365_CENTS' },
  ];
  const plans: Record<string, { days: number; cents: number }> = {};
  for (const definition of definitions) {
    const cents = Number(Deno.env.get(definition.env) ?? '');
    if (!Number.isInteger(cents) || cents < 100) throw new HttpError(500, 'server_misconfigured');
    plans[definition.code] = { days: definition.days, cents };
  }
  return plans;
}

/** Envio de e-mail via Resend. O código da chave nunca é gravado em banco nem em log. */
export async function sendLicenseEmail(
  to: string,
  name: string,
  machineId: string,
  code: string,
  expiresUtc: string,
): Promise<void> {
  const apiKey = Deno.env.get('EMAIL_API_KEY') ?? '';
  const from = Deno.env.get('EMAIL_FROM') ?? '';
  if (!apiKey || !from) throw new HttpError(500, 'server_misconfigured');

  const cleanName = name.replace(/[\r\n]+/g, ' ').trim();
  const validUntil = expiresUtc.slice(0, 10);
  const text = [
    `Olá, ${cleanName}.`,
    '',
    'Seu pagamento Pix foi confirmado e a chave do PURGEX já foi emitida.',
    '',
    `ID da máquina: ${machineId}`,
    `Validade: ${validUntil}`,
    '',
    'CHAVE DE ATIVAÇÃO',
    code,
    '',
    'Abra o PURGEX, cole essa chave na tela de ativação e clique em ATIVAR.',
    'Guarde este e-mail: a chave completa não fica salva no painel nem no servidor.',
  ].join('\n');

  const response = await fetch('https://api.resend.com/emails', {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${apiKey}`,
      'Content-Type': 'application/json',
    },
    body: JSON.stringify({
      from,
      to,
      subject: 'PURGEX — sua chave de ativação',
      text,
    }),
  });
  if (!response.ok) throw new HttpError(502, 'email_failed');
}
