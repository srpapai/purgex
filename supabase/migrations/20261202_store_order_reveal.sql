-- PURGEX — entrega segura da chave na tela da loja
-- Adiciona segredo de acesso do pedido (hash) e token emitido criptografado.
-- O código em claro NUNCA é gravado; apenas ciphertext recuperável pelo servidor.

alter table public.store_orders
  add column if not exists access_token_hash text null,
  add column if not exists license_code_enc text null,
  add column if not exists revealed_at timestamptz null;

comment on column public.store_orders.access_token_hash is 'SHA-256 hex do accessToken do pedido; o token em claro só é devolvido ao cliente na criação/reuso controlado.';
comment on column public.store_orders.license_code_enc is 'Código da licença criptografado (AES-GCM) com segredo de servidor; nunca logar nem expor ciphertext desnecessariamente.';
comment on column public.store_orders.revealed_at is 'Primeira vez em que a chave foi revelada na tela com accessToken válido.';
