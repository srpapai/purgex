// PURGEX — testes puros de licença. Deno.test + assert local (sem deps externas).
// Nunca importar index.ts: todos chamam Deno.serve no topo.

import { daysRemaining, effectiveExpiry, minDate } from './licenca.ts';

function assertEqual<T>(actual: T, expected: T, msg: string): void {
  if (!Object.is(actual, expected)) {
    throw new Error(`${msg}: esperado ${String(expected)}, obtido ${String(actual)}`);
  }
}

function assertDate(actual: Date | null, expected: Date, msg: string): void {
  if (!actual) throw new Error(`${msg}: obtido null`);
  assertEqual(actual.getTime(), expected.getTime(), msg);
}

// Datas fixas, ISO com Z — nenhum vetor usa Date.now().
const DEC31 = new Date('2026-12-31T00:00:00.000Z');
const JUN30 = new Date('2026-06-30T00:00:00.000Z');
const MAR01 = new Date('2026-03-01T00:00:00.000Z');
const INVALIDA = new Date('data-invalida');
const NOW = new Date('2026-06-01T00:00:00.000Z');

Deno.test('minDate descarta datas inválidas', () => {
  assertDate(minDate(INVALIDA, JUN30), JUN30, 'inválida no primeiro argumento');
  assertDate(minDate(DEC31, INVALIDA), DEC31, 'inválida no segundo argumento');
  assertEqual(minDate(INVALIDA, INVALIDA), null, 'todas inválidas => null');
  assertEqual(minDate(null, null), null, 'todas nulas => null');
});

Deno.test('minDate retorna a menor data válida por getTime', () => {
  assertDate(minDate(DEC31, JUN30), JUN30, 'menor por getTime');
  assertDate(minDate(JUN30, DEC31), JUN30, 'ordem dos argumentos não altera o resultado');
});

Deno.test('effectiveExpiry usa o teto assinado quando há linha no banco', () => {
  assertDate(effectiveExpiry(DEC31, JUN30, MAR01, true), JUN30, '12/31 + 06/30 => 06/30');
  assertDate(effectiveExpiry(DEC31, null, MAR01, true), DEC31, 'signed=null => 12/31');
  assertDate(effectiveExpiry(null, JUN30, MAR01, true), JUN30, 'expires=null, signed=06/30 => 06/30');
  assertDate(effectiveExpiry(null, null, MAR01, true), MAR01, 'ambos nulos com licença => signedExpiry');
});

Deno.test('effectiveExpiry sem linha no banco usa o e da chave assinada', () => {
  assertDate(effectiveExpiry(null, null, MAR01, false), MAR01, 'ambos nulos sem licença => signedExpiry');
  assertDate(effectiveExpiry(DEC31, JUN30, MAR01, false), MAR01, 'sem licença ignora expires/signed');
});

Deno.test('daysRemaining arredonda para cima e nunca negativiza', () => {
  assertEqual(daysRemaining(new Date(NOW.getTime() + 1), NOW), 1, 'now + 1ms => 1');
  assertEqual(daysRemaining(NOW, NOW), 0, 'exatamente agora => 0');
  assertEqual(daysRemaining(new Date(NOW.getTime() - 1), NOW), 0, 'passada => 0');
  assertEqual(daysRemaining(new Date(NOW.getTime() + 86_400_000), NOW), 1, '1 dia exato => 1');
  assertEqual(daysRemaining(null, NOW), -1, 'null (perpétua) => -1');
});
