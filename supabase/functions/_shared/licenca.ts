// PURGEX — helpers puros de validade de licença.
// Sem env, sem Deno.serve, sem imports externos: seguro para testar isoladamente.
// Comportamento idêntico ao validar-chave/index.ts (minDate/daysRemaining e teto efetivo).

/** Menor data válida. Datas inválidas são descartadas; null se não houver nenhuma. */
export function minDate(...datas: Array<Date | null>): Date | null {
  const validas = datas.filter((d): d is Date => !!d && !Number.isNaN(d.getTime()));
  if (validas.length === 0) return null;
  return validas.reduce((a, b) => (a.getTime() <= b.getTime() ? a : b));
}

/**
 * Teto efetivo: a validade nunca passa do contrato assinado na emissão.
 * signed (signed_expires_utc) é a validade original assinada;
 * expires (expires_utc) é a validade gravada, que pode ter sido estendida no banco.
 * Usamos o MENOR dos dois. signed nulo = sem teto assinado -> expires.
 * Sem linha no banco (chave antiga), o teto é o "e" da própria chave assinada (signedExpiry).
 */
export function effectiveExpiry(
  expires: Date | null,
  signed: Date | null,
  signedExpiry: Date | null,
  hasLicense: boolean,
): Date | null {
  return hasLicense ? (minDate(expires, signed) ?? signedExpiry) : signedExpiry;
}

/** Dias inteiros restantes (arredondando para cima). -1 = perpétua (sem campo "e"). */
export function daysRemaining(expiry: Date | null, now: Date): number {
  if (!expiry) return -1; // -1 = perpétua (sem campo "e" na chave)
  return Math.max(0, Math.ceil((expiry.getTime() - now.getTime()) / 86_400_000));
}
