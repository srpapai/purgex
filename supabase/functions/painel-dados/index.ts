// PURGEX — painel de dados do vendedor.
// Exige JWT + profile role = 'seller'. Toda leitura usa service_role no servidor.
// Nunca devolve o key_hash completo: apenas um prefixo para conferência.
// Deploy: supabase functions deploy painel-dados

type Json = Record<string, any>;

const corsHeaders: Record<string, string> = {
  'Access-Control-Allow-Origin': '*',
  'Access-Control-Allow-Headers': 'authorization, apikey, content-type, x-client-info',
  'Access-Control-Allow-Methods': 'GET, POST, OPTIONS',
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

function assertConfig(): void {
  if (!supabaseUrl || !serviceKey) throw new HttpError(500, 'server_misconfigured');
}

async function db<T = any>(path: string): Promise<T> {
  const res = await fetch(`${supabaseUrl}${path}`, {
    headers: { apikey: serviceKey, Authorization: `Bearer ${serviceKey}` },
  });
  if (!res.ok) throw new HttpError(500, 'db_error_500');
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

// Verificação manual do JWT via /auth/v1/user; role conferido em profiles.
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
    // supabase.functions.invoke() usa POST por padrão; aceitar os dois evita
    // depender da versão da biblioteca no navegador.
    if (req.method !== 'GET' && req.method !== 'POST') throw new HttpError(405, 'method_not_allowed');
    const vendedor = await requireSeller(req);

    const licencas = await db<Array<Json>>(
      '/rest/v1/licenses?select=id,key_hash,holder_name,machine_id,expires_utc,issued_at,note,revoked_at,revoked_reason' +
      `&issued_by=eq.${encodeURIComponent(vendedor)}&order=issued_at.desc`,
    );

    const ids = licencas.map((l) => String(l.id)).filter(Boolean);
    let ativacoes: Array<Json> = [];
    if (ids.length > 0) {
      ativacoes = await db<Array<Json>>(
        '/rest/v1/activations?select=license_id,machine_id,usage_count,first_seen_utc,last_seen_utc,last_counted_utc,active' +
        `&license_id=in.(${ids.map(encodeURIComponent).join(',')})`,
      );
    }

    const porLicenca = new Map<string, Array<Json>>();
    for (const a of ativacoes) {
      const id = String(a.license_id);
      const lista = porLicenca.get(id) ?? [];
      lista.push({
        machine_id: a.machine_id,
        usage_count: a.usage_count,
        first_seen_utc: a.first_seen_utc,
        last_seen_utc: a.last_seen_utc,
        last_counted_utc: a.last_counted_utc,
        active: a.active,
      });
      porLicenca.set(id, lista);
    }

    return json({
      ok: true,
      licenses: licencas.map((l) => ({
        id: l.id,
        key_hash_prefix: typeof l.key_hash === 'string' ? l.key_hash.slice(0, 12) : null,
        holder_name: l.holder_name,
        machine_id: l.machine_id,
        expires_utc: l.expires_utc,
        issued_at: l.issued_at,
        note: l.note,
        revoked_at: l.revoked_at,
        revoked_reason: l.revoked_reason,
        activations: porLicenca.get(String(l.id)) ?? [],
      })),
    });
  } catch (err) {
    const status = err instanceof HttpError ? err.status : 500;
    const reason = err instanceof HttpError ? err.reason : 'internal_error';
    return json({ ok: false, reason }, status);
  }
});
