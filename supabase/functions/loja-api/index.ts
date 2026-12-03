// PURGEX — API pública da loja (planos, cobrança Pix e status do pedido).
// Só é chamada pelo Cloudflare Worker, com x-worker-secret. Deploy:
//   supabase functions deploy loja-api --no-verify-jwt

import {
  assertConfig,
  corsHeaders,
  db,
  decryptOrderToken,
  HttpError,
  Json,
  json,
  randomAccessToken,
  readPlans,
  sha256Hex,
  supabaseUrl,
  timingSafeEqual,
} from '../_shared/loja.ts';

const workerSecret = Deno.env.get('WORKER_SECRET') ?? '';
const pagbankToken = Deno.env.get('PAGBANK_TOKEN') ?? '';
const webhookUrl = `${supabaseUrl}/functions/v1/webhook-pagbank`;

// Não existe default sandbox: criar uma cobrança na sandbox por engano pode
// gerar um Pix que nunca será pago. Falha fechado no ponto de uso (criar cobrança),
// sem derrubar as ações que não tocam o PagBank (planos/status/OPTIONS).
function pagbankBase(): string {
  const base = (Deno.env.get('PAGBANK_BASE_URL') ?? '').replace(/\/+$/, '');
  if (!base) throw new HttpError(500, 'server_misconfigured');
  return base;
}

function authorize(req: Request): void {
  const provided = req.headers.get('x-worker-secret') ?? '';
  if (!workerSecret || !timingSafeEqual(provided, workerSecret)) throw new HttpError(401, 'unauthorized');
}

function onlyText(value: unknown, max: number): string {
  return typeof value === 'string' ? value.trim().slice(0, max) : '';
}

function validateCustomer(body: Json): { name: string; email: string; taxId: string; machineId: string } {
  const name = onlyText(body.name, 120);
  const email = onlyText(body.email, 200).toLowerCase();
  const machineId = onlyText(body.machineId, 64).toUpperCase();
  const digits = onlyText(body.taxId, 20).replace(/\D/g, '');

  if (name.length < 3 || /[\r\n]/.test(name)) throw new HttpError(400, 'invalid_request');
  if (!/^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(email)) throw new HttpError(400, 'invalid_request');
  if (!/^PX-[A-Z0-9]{6,64}$/.test(machineId)) throw new HttpError(400, 'invalid_request');
  if ((digits.length !== 11 && digits.length !== 14) || /^(\d)\1+$/.test(digits)) {
    throw new HttpError(400, 'invalid_request');
  }
  return { name, email, taxId: digits, machineId };
}

async function createCharge(body: Json): Promise<Response> {
  assertConfig(['WORKER_SECRET', 'PAGBANK_TOKEN', 'PLAN_30_CENTS', 'PLAN_90_CENTS', 'PLAN_365_CENTS']);
  const customer = validateCustomer(body);
  const requestId = onlyText(body.requestId, 64);
  if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(requestId)) {
    throw new HttpError(400, 'invalid_request');
  }

  const plans = readPlans();
  const planCode = onlyText(body.plan, 3);
  const plan = plans[planCode];
  if (!plan) throw new HttpError(400, 'invalid_request');

  // Clique duplo ou recarga de página não gera segunda cobrança.
  const previous = await db<Array<Json>>(
    `/rest/v1/store_orders?select=reference_id,status,qr_text,qr_png_url,expires_at&request_id=eq.${encodeURIComponent(requestId)}&limit=1`,
  );
  if (previous[0]) {
    // Rotaciona o segredo de acesso: só o hash fica no banco; o token em claro volta ao cliente.
    const accessToken = randomAccessToken();
    const accessTokenHash = await sha256Hex(accessToken);
    await db(`/rest/v1/store_orders?request_id=eq.${encodeURIComponent(requestId)}`, {
      method: 'PATCH',
      headers: { Prefer: 'return=minimal' },
      body: JSON.stringify({ access_token_hash: accessTokenHash }),
    });
    return json({
      ok: true,
      reused: true,
      reference: previous[0].reference_id,
      status: previous[0].status ?? 'WAITING',
      qrText: previous[0].qr_text ?? '',
      qrPngUrl: previous[0].qr_png_url ?? null,
      expiresAt: previous[0].expires_at ?? null,
      accessToken,
    });
  }

  // IDs derivados do requestId: se o insert no banco falhar depois da cobrança criada,
  // uma nova tentativa usa a mesma chave de idempotência e não gera outra cobrança.
  const referenceId = requestId;
  const seed = await sha256Hex(`purgex-charge-${requestId}`);
  const chargeReference =
    `${seed.slice(0, 8)}-${seed.slice(8, 12)}-4${seed.slice(13, 16)}-a${seed.slice(17, 20)}-${seed.slice(20, 32)}`;
  const expiresAt = new Date(Date.now() + 30 * 60_000).toISOString();

  const orderRequest = {
    reference_id: referenceId,
    customer: {
      name: customer.name,
      email: customer.email,
      tax_id: customer.taxId,
    },
    items: [
      {
        name: `PURGEX ${plan.days} dias`,
        quantity: 1,
        unit_amount: plan.cents,
      },
    ],
    charges: [
      {
        reference_id: chargeReference,
        description: `PURGEX ${plan.days} dias`,
        amount: { value: plan.cents, currency: 'BRL' },
        payment_method: {
          type: 'PIX',
          pix: { expiration_date: expiresAt },
        },
      },
    ],
    notification_urls: [webhookUrl],
  };

  const baseUrl = pagbankBase();
  const response = await fetch(`${baseUrl}/orders`, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${pagbankToken}`,
      Accept: 'application/json',
      'Content-Type': 'application/json',
      'X-Idempotency-Key': referenceId,
    },
    body: JSON.stringify(orderRequest),
  });
  if (!response.ok) throw new HttpError(502, 'payment_unavailable');

  let created: Json;
  try {
    created = await response.json() as Json;
  } catch {
    throw new HttpError(502, 'payment_unavailable');
  }
  const charge = Array.isArray(created.charges) ? created.charges[0] : null;
  const qrText = typeof charge?.qr_code?.text === 'string' ? charge.qr_code.text : '';
  if (!qrText) throw new HttpError(502, 'payment_unavailable');

  const links: Array<Json> = Array.isArray(charge.links) ? charge.links : [];
  const qrPngUrl = links.find((link) => link.rel === 'QRCODE.PNG')?.href ?? null;
  const paidExpiration = charge?.payment_method?.pix?.expiration_date;
  const qrExpiresAt = typeof paidExpiration === 'string' ? new Date(paidExpiration).toISOString() : expiresAt;

  // Segredo de acesso: só o hash é persistido; o token em claro volta uma vez ao cliente.
  const accessToken = randomAccessToken();
  const accessTokenHash = await sha256Hex(accessToken);

  const rows = await db<Array<Json>>('/rest/v1/store_orders', {
    method: 'POST',
    headers: { Prefer: 'return=representation' },
    body: JSON.stringify({
      request_id: requestId,
      reference_id: referenceId,
      charge_reference: chargeReference,
      order_id: typeof created.id === 'string' ? created.id : null,
      charge_id: typeof charge.id === 'string' ? charge.id : null,
      plan_days: plan.days,
      price_cents: plan.cents,
      customer_name: customer.name,
      customer_email: customer.email,
      machine_id: customer.machineId,
      status: 'WAITING',
      qr_text: qrText,
      qr_png_url: qrPngUrl,
      expires_at: qrExpiresAt,
      access_token_hash: accessTokenHash,
    }),
  });
  if (!rows[0]) throw new HttpError(500, 'db_error');

  return json({
    ok: true,
    reused: false,
    reference: referenceId,
    status: 'WAITING',
    qrText,
    qrPngUrl,
    expiresAt: qrExpiresAt,
    accessToken,
  });
}

async function orderStatus(body: Json): Promise<Response> {
  const reference = onlyText(body.reference, 80);
  if (!reference || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(reference)) {
    throw new HttpError(400, 'invalid_request');
  }
  const rows = await db<Array<Json>>(
    `/rest/v1/store_orders?select=status,plan_days,paid_at,email_sent_at,qr_text,qr_png_url&reference_id=eq.${encodeURIComponent(reference)}&limit=1`,
  );
  const order = rows[0];
  if (!order) throw new HttpError(404, 'not_found');
  return json({
    ok: true,
    status: order.status,
    planDays: order.plan_days,
    paidAt: order.paid_at ?? null,
    emailSentAt: order.email_sent_at ?? null,
    qrText: typeof order.qr_text === 'string' ? order.qr_text : '',
    qrPngUrl: typeof order.qr_png_url === 'string' && order.qr_png_url ? order.qr_png_url : null,
  });
}

const REVEALABLE = new Set(['ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED']);

async function revealOrder(body: Json): Promise<Response> {
  assertConfig(['ORDER_TOKEN_ENC_KEY']);
  const reference = onlyText(body.reference, 80);
  const accessToken = onlyText(body.accessToken, 256);
  if (!reference || !/^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(reference)) {
    throw new HttpError(400, 'invalid_request');
  }
  if (!accessToken) throw new HttpError(400, 'invalid_request');

  const rows = await db<Array<Json>>(
    `/rest/v1/store_orders?select=status,access_token_hash,license_code_enc,revealed_at&reference_id=eq.${encodeURIComponent(reference)}&limit=1`,
  );
  const order = rows[0];
  if (!order) throw new HttpError(404, 'not_found');

  const expectedHash = typeof order.access_token_hash === 'string' ? order.access_token_hash : '';
  const providedHash = await sha256Hex(accessToken);
  if (!expectedHash || !timingSafeEqual(providedHash, expectedHash)) {
    throw new HttpError(403, 'forbidden');
  }

  const status = typeof order.status === 'string' ? order.status : '';
  if (!REVEALABLE.has(status)) throw new HttpError(409, 'not_ready');

  const enc = typeof order.license_code_enc === 'string' ? order.license_code_enc : '';
  if (!enc) throw new HttpError(409, 'not_ready');

  const code = await decryptOrderToken(enc);

  if (!order.revealed_at) {
    await db(`/rest/v1/store_orders?reference_id=eq.${encodeURIComponent(reference)}&revealed_at=is.null`, {
      method: 'PATCH',
      headers: { Prefer: 'return=minimal' },
      body: JSON.stringify({ revealed_at: new Date().toISOString() }),
    });
  }

  return json({ ok: true, status, code });
}

Deno.serve(async (req: Request): Promise<Response> => {
  if (req.method === 'OPTIONS') return new Response(null, { status: 204, headers: corsHeaders });

  try {
    authorize(req);
    if (req.method !== 'POST') throw new HttpError(405, 'method_not_allowed');

    let body: Json;
    try {
      body = await req.json() as Json;
    } catch {
      throw new HttpError(400, 'invalid_request');
    }
    if (!body || typeof body !== 'object' || Array.isArray(body)) throw new HttpError(400, 'invalid_request');

    const action = onlyText(body.action, 20);
    if (action === 'planos') {
      assertConfig(['PLAN_30_CENTS', 'PLAN_90_CENTS', 'PLAN_365_CENTS']);
      const plans = readPlans();
      return json({
        ok: true,
        plans: Object.entries(plans).map(([code, plan]) => ({
          code,
          days: plan.days,
          priceCents: plan.cents,
        })),
      });
    }
    if (action === 'criar') return await createCharge(body);
    if (action === 'status') return await orderStatus(body);
    if (action === 'revelar' || action === 'reveal') return await revealOrder(body);
    throw new HttpError(400, 'invalid_request');
  } catch (error) {
    const status = error instanceof HttpError ? error.status : 500;
    const reason = error instanceof HttpError ? error.reason : 'internal_error';
    // Nunca devolver corpo do PagBank, token, chave ou detalhe de exceção.
    return json({ ok: false, reason }, status);
  }
});
