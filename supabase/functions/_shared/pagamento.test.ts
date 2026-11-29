// PURGEX — testes reais da lógica de pagamento (helpers puros).
// Sem jsr, sem rede, sem Deno.serve e sem importar index.ts.
// Rodar: npx deno test supabase/functions/_shared/pagamento.test.ts

import { sha256Hex } from './loja.ts';
import {
  authenticityOk,
  currencyOk,
  extractCharge,
  extractReference,
  paymentDecision,
  rawAmountToCents,
} from './pagamento.ts';

function assertEquals(actual: unknown, expected: unknown, label = 'valor'): void {
  if (!Object.is(actual, expected)) {
    throw new Error(`${label}: esperado ${String(expected)}, obtido ${String(actual)}`);
  }
}

Deno.test('sha256Hex — vetores token-payload', async () => {
  assertEquals(
    await sha256Hex('TOKEN-{"a":1}'),
    '17f4b704c109c2d76b16c9a78189bfaf646c9ea54b491c6040697c98ae8fd28a',
    'sha256Hex a',
  );
  assertEquals(
    await sha256Hex('TOKEN-{"status":"PAID"}'),
    '33345fcb7842cdc198fa9082740e3099979a7d6fc3ca625fd36b26071c6f800e',
    'sha256Hex status',
  );
});

Deno.test('authenticityOk — normalização e tempo constante', async () => {
  const raw = '{"a":1}';
  const hex = '17f4b704c109c2d76b16c9a78189bfaf646c9ea54b491c6040697c98ae8fd28a';
  assertEquals(await authenticityOk('TOKEN', raw, hex.toUpperCase()), true, 'hex maiúsculas');
  assertEquals(await authenticityOk('TOKEN', raw, `0${hex.slice(1)}`), false, '1 char diferente');
  assertEquals(await authenticityOk('TOKEN', raw, ''), false, 'vazio');
  assertEquals(await authenticityOk('TOKEN', raw, null), false, 'null');
  assertEquals(await authenticityOk('TOKEN', raw, undefined), false, 'undefined');
  assertEquals(await authenticityOk('TOKEN', raw, `  ${hex}  `), true, 'trim');
});

Deno.test('currencyOk — somente BRL, sem trim', () => {
  assertEquals(currencyOk('BRL'), true, 'BRL');
  assertEquals(currencyOk('brl'), true, 'brl');
  assertEquals(currencyOk(' BRL '), false, ' BRL ');
  assertEquals(currencyOk('USD'), false, 'USD');
  assertEquals(currencyOk(null), false, 'null');
  assertEquals(currencyOk(undefined), false, 'undefined');
});

Deno.test('rawAmountToCents — reais vs centavos', () => {
  assertEquals(rawAmountToCents('10.00'), 1000, '10.00');
  assertEquals(rawAmountToCents(1000), 1000, '1000');
  assertEquals(rawAmountToCents('1000'), 1000, "'1000'");
  assertEquals(rawAmountToCents(10), 10, '10');
  assertEquals(rawAmountToCents('10.5'), 1050, '10.5');
  assertEquals(rawAmountToCents('0.01'), 1, '0.01');
  assertEquals(rawAmountToCents('0.005'), 1, '0.005');
  assertEquals(Number.isNaN(rawAmountToCents('10,00')), true, '10,00');
  assertEquals(Number.isNaN(rawAmountToCents(undefined)), true, 'undefined');
  assertEquals(rawAmountToCents(null), 0, 'null');
});

Deno.test('paymentDecision — replica webhook', () => {
  assertEquals(paymentDecision('PAID', 1000, 1000, true, 'WAITING'), 'issue', 'pago ok');
  assertEquals(paymentDecision('PAID', 999, 1000, true, 'WAITING'), 'review', 'valor divergente');
  assertEquals(paymentDecision('PAID', 1000, 1000, false, 'WAITING'), 'review', 'moeda divergente');
  assertEquals(paymentDecision('PAID', 1000, 1000, true, 'ISSUED'), 'ignore', 'já emitido');
  assertEquals(paymentDecision('PAID', 1000, 1000, true, 'EMAIL_SENT'), 'ignore', 'e-mail enviado');
  assertEquals(paymentDecision('PAID', 1000, 1000, true, 'EMAIL_FAILED'), 'ignore', 'e-mail falhou');
  assertEquals(paymentDecision('PAID', 1000, 1000, true, 'REVIEW'), 'ignore', 'em revisão');
  assertEquals(paymentDecision('PAID', NaN, 1000, true, 'WAITING'), 'review', 'valor inválido');
  assertEquals(paymentDecision('PAID', 999, 1000, true, 'PAID'), 'review', 'pedido pago divergente');
  assertEquals(paymentDecision('PAID', 999, 1000, true, 'ISSUED'), 'ignore', 'divergente já emitido');
  assertEquals(paymentDecision('DECLINED', 0, 1000, true, 'WAITING'), 'declined', 'recusado');
  assertEquals(paymentDecision('CANCELED', 0, 1000, true, 'WAITING'), 'canceled', 'cancelado');
  assertEquals(paymentDecision('DECLINED', 0, 1000, true, 'PAID'), 'ignore', 'recusado pedido pago');
  assertEquals(paymentDecision('ISSUED', 0, 1000, true, 'WAITING'), 'ignore', 'status intermediário');
  assertEquals(paymentDecision(null, 0, 1000, true, 'WAITING'), 'ignore', 'status ausente');
});

Deno.test('extractCharge / extractReference — precedência da cobrança', () => {
  const payload = {
    reference_id: 'PEDIDO-1',
    amount: { value: '10.00', currency: 'BRL' },
    charges: [{ reference_id: 'COBRANCA-1', status: 'PAID' }],
  };
  const charge = extractCharge(payload);
  assertEquals(charge.reference_id, 'COBRANCA-1', 'charge.reference_id');
  assertEquals(charge.status, 'PAID', 'charge.status');
  assertEquals(extractReference(payload), 'COBRANCA-1', 'reference da cobrança');
  assertEquals(extractReference({ reference_id: 'PEDIDO-2' }), 'PEDIDO-2', 'reference do pedido');
  assertEquals(
    extractReference({ charges: [{}], reference_id: 'PEDIDO-3' }),
    'PEDIDO-3',
    'fallback quando cobrança não tem reference',
  );
  assertEquals(extractCharge({ charges: [] }).reference_id, undefined, 'charges vazio => {}');
  assertEquals(extractCharge(payload).amount, undefined, 'cobrança não herda amount do pedido');
});
