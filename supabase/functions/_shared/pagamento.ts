// PURGEX — helpers puros da decisão de pagamento do webhook PagBank.
// Aditivos: não leem env, não abrem servidor e não dependem de nada externo.
// sha256Hex/timingSafeEqual são reutilizados de loja.ts (mesmas assinaturas).

import { sha256Hex, timingSafeEqual } from './loja.ts';

/** Autenticidade do webhook: SHA-256(token + payload cru), não HMAC.
 * O header é normalizado (trim + lower) e comparado em tempo constante. */
export async function authenticityOk(
  token: string,
  raw: string,
  provided: string | null | undefined,
): Promise<boolean> {
  const value = (provided ?? '').trim().toLowerCase();
  if (!value) return false;
  const expected = await sha256Hex(`${token}-${raw}`);
  return timingSafeEqual(value, expected);
}

/** Só BRL, sem trim: " BRL " é rejeitado. */
export function currencyOk(currency: unknown): boolean {
  return typeof currency === 'string' && currency.toUpperCase() === 'BRL';
}

/** PagBank envia "10.00" (reais) ou 1000 (centavos).
 * A presença de '.' decide a multiplicação por 100. */
export function rawAmountToCents(rawValue: unknown): number {
  const n = Number(rawValue);
  if (!Number.isFinite(n)) return NaN;
  return String(rawValue).includes('.') ? Math.round(n * 100) : Math.round(n);
}

export type PaymentDecision = 'ignore' | 'declined' | 'canceled' | 'review' | 'issue';

/** Replica exatamente webhook-pagbank/index.ts:89-113, sem I/O.
 * Chamador é responsável por executar updateOrder/claimOrder/e-mail na mesma ordem. */
export function paymentDecision(
  status: unknown,
  paidCents: number,
  priceCents: number,
  brl: boolean,
  orderStatus: unknown,
): PaymentDecision {
  const current = typeof status === 'string' ? status : '';

  if (current !== 'PAID') {
    if (orderStatus === 'WAITING' && (current === 'DECLINED' || current === 'CANCELED')) {
      return current === 'DECLINED' ? 'declined' : 'canceled';
    }
    return 'ignore';
  }

  if (!Number.isInteger(paidCents) || paidCents !== priceCents || !brl) {
    if (orderStatus === 'WAITING' || orderStatus === 'PAID') return 'review';
    return 'ignore';
  }

  if (['ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED', 'REVIEW'].includes(orderStatus as string)) {
    return 'ignore';
  }

  return 'issue';
}

/** O webhook pode trazer o pedido inteiro ou apenas a cobrança. */
export function extractCharge(payload: Record<string, any>): Record<string, any> {
  return Array.isArray(payload.charges) ? (payload.charges[0] ?? {}) : payload;
}

/** Precedência: reference_id da cobrança, depois do pedido. */
export function extractReference(payload: Record<string, any>): string {
  const charge = extractCharge(payload);
  return charge.reference_id || payload.reference_id;
}
