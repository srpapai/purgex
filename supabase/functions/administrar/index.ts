// PURGEX — administração de licenças pelo vendedor.
// Ações: revoke (por license_id ou key_hash) e reset_activation.
// Exige JWT + profile role = 'seller'. Deploy: supabase functions deploy administrar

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

function assertConfig(): void {
  if (!supabaseUrl || !serviceKey) throw new HttpError(500, 'server_misconfigured');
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

// Só opera licenças emitidas pelo próprio vendedor, mesmo com service_role.
async function localizarLicencia(ator: string, body: Json): Promise<string> {
  const licenseId = typeof body.licenseId === 'string' ? body.licenseId.trim() : '';
  const keyHash = typeof body.keyHash === 'string' ? body.keyHash.trim().toLowerCase() : '';

  if (licenseId) {
    const linhas = await db<Array<Json>>(
      `/rest/v1/licenses?select=id&id=eq.${encodeURIComponent(licenseId)}&issued_by=eq.${encodeURIComponent(ator)}&limit=1`,
    );
    const id = linhas[0]?.id;
    if (!id) throw new HttpError(404, 'not_found');
    return id as string;
  }

  if (/^[a-f0-9]{64}$/.test(keyHash)) {
    const linhas = await db<Array<Json>>(
      `/rest/v1/licenses?select=id&key_hash=eq.${encodeURIComponent(keyHash)}&issued_by=eq.${encodeURIComponent(ator)}&limit=1`,
    );
    const id = linhas[0]?.id;
    if (!id) throw new HttpError(404, 'not_found');
    return id as string;
  }

  throw new HttpError(400, 'invalid_request');
}

// Auditoria é acessória: a ação principal já foi persistida quando ela é gravada.
// Uma falha aqui não pode virar 500 — o cliente repetiria a ação e duplicaria o efeito.
async function writeAudit(ator: string, action: string, licenseId: string, detail: Json): Promise<void> {
  try {
    await db('/rest/v1/audit', {
      method: 'POST',
      body: JSON.stringify({ actor: ator, action, license_id: licenseId, detail }),
    });
  } catch {
    console.error('audit_write_failed', action);
  }
}

Deno.serve(async (req: Request): Promise<Response> => {
  if (req.method === 'OPTIONS') return new Response(null, { status: 204, headers: corsHeaders });

  try {
    assertConfig();
    if (req.method !== 'POST') throw new HttpError(405, 'method_not_allowed');
    const ator = await requireSeller(req);

    let body: Json;
    try {
      body = await req.json() as Json;
    } catch {
      throw new HttpError(400, 'invalid_request');
    }
    const action = typeof body.action === 'string' ? body.action.trim() : '';
    if (action !== 'revoke' && action !== 'reset_activation' && action !== 'update') {
      throw new HttpError(400, 'invalid_request');
    }

    const licenseId = await localizarLicencia(ator, body);
    const agora = new Date().toISOString();

    if (action === 'revoke') {
      const reason = typeof body.reason === 'string' ? body.reason.trim().slice(0, 500) : '';
      await db(`/rest/v1/licenses?id=eq.${encodeURIComponent(licenseId)}`, {
        method: 'PATCH',
        headers: { Prefer: 'return=representation' },
        body: JSON.stringify({ revoked_at: agora, revoked_reason: reason || null }),
      });
      await writeAudit(ator, 'revoke', licenseId, { reason: reason || null });
    } else if (action === 'update') {
      const patch: Json = {};
      if (typeof body.holderName === 'string') patch.holder_name = body.holderName.trim().slice(0, 200);
      if (typeof body.note === 'string') patch.note = body.note.trim().slice(0, 1000) || null;
      if (Object.prototype.hasOwnProperty.call(body, 'expiresUtc')) {
        // signed_expires_utc é a validade original assinada na emissão; expires_utc
        // é a validade efetiva (já encurtada, quando houve encurtamento anterior).
        const linhas = await db<Array<Json>>(
          `/rest/v1/licenses?select=signed_expires_utc,expires_utc&id=eq.${encodeURIComponent(licenseId)}&limit=1`,
        );
        const linha = linhas[0] ?? {};
        const signedRaw = typeof linha.signed_expires_utc === 'string' ? linha.signed_expires_utc : null;
        const atualRaw = typeof linha.expires_utc === 'string' ? linha.expires_utc : null;
        const raw = body.expiresUtc;

        if (raw === null || raw === '' || raw === undefined) {
          // Restaura a validade assinada: sem expires_utc no banco, validar-chave
          // volta a usar o "e" do payload assinado. signed nulo = perpétua.
          patch.expires_utc = signedRaw;
        } else if (typeof raw === 'string' && !Number.isNaN(Date.parse(raw))) {
          const novoMs = Date.parse(raw);
          let limiteMs = NaN;
          if (signedRaw) {
            // Compara com a ASSINADA, não com a atual: assim um encurtamento
            // anterior não pode ser desfeito aos poucos (extensão incremental).
            limiteMs = Date.parse(signedRaw);
          } else if (atualRaw) {
            // Estado legado sem validade assinada gravada: usa a atual (fail-closed).
            limiteMs = Date.parse(atualRaw);
          } else {
            // Perpétua de verdade (assinada e atual nulas): qualquer data é extensão.
            throw new HttpError(400, 'expiry_beyond_signed');
          }
          if (!Number.isFinite(limiteMs) || novoMs > limiteMs) {
            throw new HttpError(400, 'expiry_beyond_signed');
          }
          patch.expires_utc = new Date(novoMs).toISOString();
        } else {
          throw new HttpError(400, 'invalid_expires');
        }
      }
      if (Object.keys(patch).length === 0) throw new HttpError(400, 'nothing_to_update');
      await db(`/rest/v1/licenses?id=eq.${encodeURIComponent(licenseId)}`, {
        method: 'PATCH',
        headers: { Prefer: 'return=representation' },
        body: JSON.stringify(patch),
      });
      await writeAudit(ator, 'update', licenseId, patch);
    } else {
      // Com machineId: libera só aquela máquina. Sem machineId: libera todas
      // as ativações ativas da licença (transferência).
      const machineId = typeof body.machineId === 'string' ? body.machineId.trim() : '';
      let path = `/rest/v1/activations?license_id=eq.${encodeURIComponent(licenseId)}&active=eq.true`;
      if (machineId) path += `&machine_id=eq.${encodeURIComponent(machineId)}`;

      // Reset completo: libera a máquina e zera a contagem de uso para que a
      // próxima ativação recomece do zero (usage_count e janela de 15 min).
      await db(path, {
        method: 'PATCH',
        headers: { Prefer: 'return=representation' },
        body: JSON.stringify({ active: false, usage_count: 0, last_counted_utc: null }),
      });
      await writeAudit(ator, 'reset_activation', licenseId, { machine_id: machineId || null });
    }

    return json({ ok: true, action, licenseId });
  } catch (err) {
    const status = err instanceof HttpError ? err.status : 500;
    const reason = err instanceof HttpError ? err.reason : 'internal_error';
    return json({ ok: false, reason }, status);
  }
});
