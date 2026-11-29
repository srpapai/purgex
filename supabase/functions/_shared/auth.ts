// PURGEX — helpers puros de autenticação/MFA.
// Sem env, sem Deno.serve, sem imports externos: seguro para testar isoladamente.
// Quem lança HttpError continua sendo cada index.ts; aqui só há decisão pura.

/** Lê o "aal" do payload de um JWT (base64url). Qualquer falha fail-closed: aal1. */
export function jwtAal(token: string): string {
  try {
    const segment = token.split('.')[1];
    if (!segment) return 'aal1';
    const claims = JSON.parse(atob(segment.replace(/-/g, '+').replace(/_/g, '/'))) as { aal?: unknown };
    return typeof claims.aal === 'string' ? claims.aal : 'aal1';
  } catch {
    return 'aal1';
  }
}

export type MfaCheck = 'ok' | 'server_misconfigured' | 'mfa_required';

/**
 * MFA é obrigatório: configuração ausente é erro de servidor (fail-closed),
 * nunca uma autorização implícita com sessão aal1.
 * A ordem importa: env primeiro (503), depois aal (403) — sem trim.
 */
export function checkMfa(aal: string, requiredRaw: string | undefined | null): MfaCheck {
  if ((requiredRaw ?? '').toLowerCase() !== 'true') return 'server_misconfigured';
  if (aal !== 'aal2') return 'mfa_required';
  return 'ok';
}
