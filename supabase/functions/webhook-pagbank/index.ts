// PURGEX — webhook PagBank: confirma o Pix, emite a chave assinada e envia por e-mail.
// A autenticidade é conferida com SHA-256(token + payload cru), no header
// x-authenticity-token. Deploy: supabase functions deploy webhook-pagbank --no-verify-jwt

import {
  assertConfig,
  corsHeaders,
  db,
  getSellerId,
  HttpError,
  Json,
  json,
  sha256Hex,
  signLicense,
  timingSafeEqual,
  sendLicenseEmail,
} from '../_shared/loja.ts';

const pagbankToken = Deno.env.get('PAGBANK_TOKEN') ?? '';

function ack(): Response {
  // Resposta curta e sem dados: evita reenvios infinitos do PagBank sem vazar informação.
  return json({ received: true });
}

async function updateOrder(referenceId: string, values: Json): Promise<void> {
  const encoded = encodeURIComponent(referenceId);
  await db(`/rest/v1/store_orders?reference_id=eq.${encoded}`, {
    method: 'PATCH',
    headers: { Prefer: 'return=minimal' },
    body: JSON.stringify(values),
  });
}

/** Reserva a emissão: só a requisição que trocar WAITING -> ISSUED continua.
 * O UPDATE + filtro de status são atômicos no PostgREST, então notificações
 * concorrentes do PagBank recebem uma lista vazia e saem sem gerar outra chave. */
async function claimOrder(orderId: string, values: Json): Promise<boolean> {
  const rows = await db<Array<Json>>(
    `/rest/v1/store_orders?id=eq.${encodeURIComponent(orderId)}&status=eq.WAITING`,
    {
      method: 'PATCH',
      headers: { Prefer: 'return=representation', Accept: 'application/json' },
      body: JSON.stringify(values),
    },
  );
  return Array.isArray(rows) && rows.length > 0;
}

Deno.serve(async (req: Request): Promise<Response> => {
  if (req.method === 'OPTIONS') return new Response(null, { status: 204, headers: corsHeaders });
  if (req.method !== 'POST') return json({ received: false }, 405);

  try {
    assertConfig(['PAGBANK_TOKEN', 'LICENSE_PRIVATE_PEM', 'EMAIL_API_KEY', 'EMAIL_FROM']);

    const raw = await req.text();
    if (!raw) return json({ received: false }, 400);

    const expected = await sha256Hex(`${pagbankToken}-${raw}`);
    const provided = (req.headers.get('x-authenticity-token') ?? '').trim().toLowerCase();
    if (!provided || !timingSafeEqual(provided, expected)) return json({ received: false }, 401);

    let payload: Json;
    try {
      // O corpo já foi lido como texto para a assinatura; req.json() o consideraria consumido.
      payload = JSON.parse(raw) as Json;
    } catch {
      return json({ received: false }, 400);
    }

    // O webhook pode trazer o pedido inteiro ou apenas a cobrança.
    const charge: Json = Array.isArray(payload.charges) ? (payload.charges[0] ?? {}) : payload;
    if (!charge || typeof charge !== 'object') return ack();

    const chargeRef = typeof charge.reference_id === 'string' ? charge.reference_id : '';
    const orderRef = typeof payload.reference_id === 'string' ? payload.reference_id : '';
    const reference = chargeRef || orderRef;
    if (!reference) return ack();

    const encoded = encodeURIComponent(reference);
    const [byOrder, byCharge] = await Promise.all([
      db<Array<Json>>(`/rest/v1/store_orders?select=*&reference_id=eq.${encoded}&limit=1`),
      db<Array<Json>>(`/rest/v1/store_orders?select=*&charge_reference=eq.${encoded}&limit=1`),
    ]);
    const order = byOrder[0] ?? byCharge[0];
    if (!order) return ack(); // notificação de outro pedido; nada a fazer.

    const status = typeof charge.status === 'string' ? charge.status : '';
    if (status !== 'PAID') {
      if (order.status === 'WAITING' && (status === 'DECLINED' || status === 'CANCELED')) {
        await updateOrder(order.reference_id, { status: status === 'DECLINED' ? 'DECLINED' : 'CANCELED' });
      }
      return ack();
    }

    // PagBank pode enviar "10.00" (reais) ou 1000 (centavos). Normalizar antes de comparar.
    const rawValue = charge?.amount?.value;
    const rawAmount = Number(rawValue);
    const paidCents = Number.isFinite(rawAmount)
      ? (String(rawValue).includes('.') ? Math.round(rawAmount * 100) : Math.round(rawAmount))
      : NaN;
    const currency = charge?.amount?.currency;
    const currencyOk = typeof currency === 'string' && currency.toUpperCase() === 'BRL';
    if (!Number.isInteger(paidCents) || paidCents !== order.price_cents || !currencyOk) {
      // Valor/moeda diferente do plano comprado: não emite chave; deixa para conferência manual.
      if (order.status === 'WAITING' || order.status === 'PAID') {
        await updateOrder(order.reference_id, { status: 'REVIEW', paid_at: new Date().toISOString() });
      }
      return ack();
    }

    if (['ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED', 'REVIEW'].includes(order.status as string)) return ack();

    const now = new Date();

    // Reserva atômica ANTES de assinar/enviar: só quem vence a corrida emite a chave.
    // O perdedor recebe 200 (já processado) e sai sem gerar nem envidar nada.
    const claimed = await claimOrder(String(order.id), {
      status: 'ISSUED',
      paid_at: now.toISOString(),
      issued_at: now.toISOString(),
    });
    if (!claimed) return ack();

    const expires = new Date(now.getTime() + Number(order.plan_days) * 86_400_000).toISOString();
    const code = await signLicense({ n: order.customer_name, m: order.machine_id, e: expires });
    const keyHash = await sha256Hex(code);
    const sellerId = await getSellerId();

    const inserted = await db<Array<Json>>('/rest/v1/licenses', {
      method: 'POST',
      headers: { Prefer: 'return=representation' },
      body: JSON.stringify({
        key_hash: keyHash,
        holder_name: order.customer_name,
        machine_id: order.machine_id,
        expires_utc: expires,
        signed_expires_utc: expires,
        issued_by: sellerId,
        note: `PagBank ${order.reference_id}`,
      }),
    });
    const licenseId = inserted[0]?.id;
    if (!licenseId) throw new HttpError(500, 'db_error');

    try {
      await db('/rest/v1/audit', {
        method: 'POST',
        body: JSON.stringify({
          actor: sellerId,
          action: 'issue_store',
          license_id: licenseId,
          detail: {
            order_reference: order.reference_id,
            days: order.plan_days,
            key_hash_prefix: keyHash.slice(0, 12),
          },
        }),
      });
    } catch {
      // Auditoria é acessória: a chave já foi criada. Devolver 500 aqui alimentaria
      // retry do PagBank e poderia duplicar o efeito. Log sem segredos nem chave.
      console.error('audit_issue_store_failed');
    }

    await updateOrder(order.reference_id, { license_id: licenseId });

    try {
      await sendLicenseEmail(
        order.customer_email,
        order.customer_name,
        order.machine_id,
        code,
        expires,
      );
      await updateOrder(order.reference_id, { status: 'EMAIL_SENT', email_sent_at: new Date().toISOString() });
    } catch {
      // A chave já foi emitida e o hash salvo; não há como reenviar o código em claro.
      // O pedido fica marcado para o vendedor tratar manualmente e o PagBank não reenvia.
      await updateOrder(order.reference_id, { status: 'EMAIL_FAILED' });
    }

    return ack();
  } catch (error) {
    // 5xx faz o PagBank tentar de novo. Nunca devolver token, chave ou exceção.
    const status = error instanceof HttpError ? error.status : 500;
    const reason = error instanceof HttpError ? error.reason : 'internal_error';
    return json({ received: false, reason }, status >= 500 ? 500 : status);
  }
});
