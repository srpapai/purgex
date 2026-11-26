-- =====================================================================
-- PURGEX — loja PagBank + Pix (pedidos e entrega por e-mail)
-- =====================================================================
-- Roda uma vez no SQL Editor do Supabase. A chave privada NUNCA entra aqui.
-- `store_orders` guarda o que é necessário para emitir e entregar a chave;
-- o código da chave em claro NÃO é gravado (apenas em licenses.key_hash).

create table if not exists public.store_orders (
  id               uuid primary key default gen_random_uuid(),
  request_id       text not null unique,
  reference_id     text not null unique,
  charge_reference text null unique,
  order_id         text null,
  charge_id        text null,
  plan_days        integer not null check (plan_days in (30, 90, 365)),
  price_cents      integer not null check (price_cents > 0),
  customer_name    text not null,
  customer_email   text not null,
  machine_id       text not null,
  status           text not null default 'WAITING' check (
    status in ('WAITING', 'PAID', 'ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED', 'REVIEW', 'DECLINED', 'CANCELED')
  ),
  qr_text          text null,
  qr_png_url       text null,
  expires_at       timestamptz null,
  paid_at          timestamptz null,
  license_id       uuid null references public.licenses(id) on delete set null,
  issued_at        timestamptz null,
  email_sent_at    timestamptz null,
  created_at       timestamptz not null default now()
);

comment on table public.store_orders is 'Pedidos PagBank/Pix. Nunca guardar o código da chave em claro.';
comment on column public.store_orders.request_id is 'ID gerado pela página; evita cobrança duplicada em clique duplo.';
comment on column public.store_orders.reference_id is 'reference_id enviado ao PagBank; chave de consulta do pedido.';
comment on column public.store_orders.charge_reference is 'reference_id da cobrança; aceito também no webhook.';
comment on column public.store_orders.status is 'WAITING -> PAID -> ISSUED -> EMAIL_SENT; EMAIL_FAILED exige reenvio manual.';

create index if not exists store_orders_reference_idx on public.store_orders (reference_id);
create index if not exists store_orders_charge_reference_idx on public.store_orders (charge_reference);
create index if not exists store_orders_created_at_idx on public.store_orders (created_at desc);

-- RLS ligada: anon e authenticated não leem nem escrevem. A loja e o webhook
-- usam service_role dentro das Edge Functions, exatamente como as demais funções.
alter table public.store_orders enable row level security;

drop policy if exists "loja: service_role total" on public.store_orders;
create policy "loja: service_role total"
  on public.store_orders for all to service_role
  using (true) with check (true);
