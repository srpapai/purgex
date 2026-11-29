// PURGEX — testes puros de autenticação/MFA. Deno.test + assert local (sem deps externas).
// Nunca importar index.ts: todos chamam Deno.serve no topo.

import { checkMfa, jwtAal } from './auth.ts';

function assertEqual<T>(actual: T, expected: T, msg: string): void {
  if (!Object.is(actual, expected)) {
    throw new Error(`${msg}: esperado ${String(expected)}, obtido ${String(actual)}`);
  }
}

// Base64url local: basta para gerar o segmento do payload sem libs externas.
function segmento(claims: unknown): string {
  return btoa(JSON.stringify(claims))
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/, '');
}

function token(claims: unknown): string {
  return `header.${segmento(claims)}.assinatura`;
}

Deno.test('jwtAal lê aal2 do payload', () => {
  assertEqual(jwtAal(token({ aal: 'aal2' })), 'aal2', 'aal2 assinado');
});

Deno.test('jwtAal converte base64url (- e _) antes do atob', () => {
  // "ÿÿú" gera "/" e "+" em base64 (=> "_" e "-") no segmento.
  assertEqual(jwtAal(token({ aal: 'aal2', n: 'ÿÿú' })), 'aal2', 'base64url com - e _');
});

Deno.test('jwtAal fail-closed sem segmento ou com segmento inválido', () => {
  assertEqual(jwtAal('so-um-segmento'), 'aal1', 'sem segundo segmento');
  assertEqual(jwtAal(''), 'aal1', 'token vazio');
  assertEqual(jwtAal('header.!!!.assinatura'), 'aal1', 'atob falha');
  assertEqual(jwtAal(token({ sub: 'usuario' })), 'aal1', 'claims sem aal');
  assertEqual(jwtAal(token({ aal: 2 })), 'aal1', 'aal não-string');
});

Deno.test('checkMfa exige configuração válida antes de avaliar o aal', () => {
  assertEqual(checkMfa('aal2', 'true'), 'ok', 'aal2 + true');
  assertEqual(checkMfa('aal1', 'true'), 'mfa_required', 'aal1 + true');
  assertEqual(checkMfa('aal2', undefined), 'server_misconfigured', 'env ausente');
  assertEqual(checkMfa('aal2', null), 'server_misconfigured', 'env nula');
  assertEqual(checkMfa('aal2', 'TRUE'), 'ok', 'case-insensitive');
  assertEqual(checkMfa('aal2', ' true '), 'server_misconfigured', 'sem trim');
  assertEqual(checkMfa('aal1', undefined), 'server_misconfigured', 'env primeiro que o aal');
  assertEqual(checkMfa('aal1', ''), 'server_misconfigured', 'env vazia');
});
