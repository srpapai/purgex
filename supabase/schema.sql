-- =====================================================================
-- PURGEX — schema do sistema de licenças (Supabase / Postgres)
-- =====================================================================
-- Roda uma vez no SQL Editor do Supabase (ou com `supabase db push`).
-- A chave privada NUNCA entra neste banco: guardamos só o SHA-256 do código.
-- `service_role` é usado apenas dentro das Edge Functions; o navegador e o
-- app nunca recebem essa chave.
-- ---------------------------------------------------------------------

create extension if not exists pgcrypto;

-- Papéis padrão do Supabase. Não faz nada se o projeto já os tiver.
do $$
begin
  if not exists (select 1 from pg_roles where rolname = 'service_role') then
    create role service_role nologin;
  end if;
  if not exists (select 1 from pg_roles where rolname = 'authenticated') then
    create role authenticated nologin;
  end if;
  if not exists (select 1 from pg_roles where rolname = 'anon') then
    create role anon nologin;
  end if;
end
$$;

-- ---------------------------------------------------------------------
-- profiles: um registro por usuário do Supabase Auth.
-- `role = seller` é o que autoriza emitir, revogar e consultar o painel.
-- ---------------------------------------------------------------------
create table if not exists public.profiles (
  user_id      uuid primary key references auth.users(id) on delete cascade,
  display_name text not null default '',
  role         text not null default 'customer' check (role in ('seller', 'customer')),
  created_at   timestamptz not null default now()
);

comment on table public.profiles is 'Perfis dos usuários do Auth; somente seller pode usar as funções de emissão e administração.';
comment on column public.profiles.role is 'seller = vendedor; customer = cliente (padrão).';

-- ---------------------------------------------------------------------
-- licenses: uma linha por chave emitida.
-- `key_hash` é o SHA-256 do código completo (base64.base64), em minúsculas.
-- `issued_by` é o vendedor que emitiu (dono do registro para o painel).
-- `owner_id` é o vínculo opcional com a conta do cliente, usado pela política
--   de SELECT do cliente. Decisão documentada: usamos AMBAS as colunas —
--   issued_by identifica o vendedor; owner_id identifica o cliente logado.
-- ---------------------------------------------------------------------
create table if not exists public.licenses (
  id                 uuid primary key default gen_random_uuid(),
  key_hash           text not null unique,
  holder_name        text not null,
  machine_id         text not null,
  expires_utc        timestamptz null,
  signed_expires_utc timestamptz null,
  issued_by          uuid null references auth.users(id) on delete set null,
  owner_id           uuid null references auth.users(id) on delete set null,
  issued_at          timestamptz not null default now(),
  note               text null,
  revoked_at         timestamptz null,
  revoked_reason     text null
);

comment on table public.licenses is 'Chaves emitidas. Nunca guardar o código em claro, apenas key_hash.';
comment on column public.licenses.key_hash is 'SHA-256 hexadecimal do código completo; único.';
comment on column public.licenses.issued_by is 'Vendedor que emitiu a chave; base do painel e da política de leitura.';
comment on column public.licenses.owner_id is 'Cliente logado, quando houver conta; usado apenas para SELECT do cliente.';
comment on column public.licenses.expires_utc is 'Nulo = chave perpétua (campo e ausente no JSON assinado). Pode ser encurtado; nunca estendido além de signed_expires_utc.';
comment on column public.licenses.signed_expires_utc is 'Validade original assinada na emissão; nunca alterada por encurtamentos. Nulo = perpétua.';

-- ---------------------------------------------------------------------
-- activations: no máximo uma linha por (licença, máquina).
-- `last_counted_utc` controla a contagem de uso: só incrementa quando
-- now - last_counted_utc >= 15 minutos.
-- ---------------------------------------------------------------------
create table if not exists public.activations (
  id               uuid primary key default gen_random_uuid(),
  license_id       uuid not null references public.licenses(id) on delete cascade,
  machine_id       text not null,
  first_seen_utc   timestamptz not null default now(),
  last_seen_utc    timestamptz not null default now(),
  last_counted_utc timestamptz null,
  usage_count      integer not null default 0 check (usage_count >= 0),
  active           boolean not null default true,
  constraint activations_license_machine_key unique (license_id, machine_id)
);

comment on table public.activations is 'ativações por máquina; active = true conta para o limite de ativações.';
comment on column public.activations.last_counted_utc is 'Última vez em que usage_count foi incrementado (intervalo mínimo: 15 minutos).';

-- ---------------------------------------------------------------------
-- audit: trilha de emissão, revogação, transferência etc.
-- `detail` nunca recebe o código da chave nem o hash completo.
-- ---------------------------------------------------------------------
create table if not exists public.audit (
  id         uuid primary key default gen_random_uuid(),
  actor      uuid null references auth.users(id) on delete set null,
  action     text not null,
  license_id uuid null references public.licenses(id) on delete set null,
  detail     jsonb not null default '{}'::jsonb,
  at         timestamptz not null default now()
);

comment on table public.audit is 'Auditoria de ações do vendedor. Sem código de licença, sem hash completo, sem tokens.';

-- ---------------------------------------------------------------------
-- Índices
-- ---------------------------------------------------------------------
create index if not exists licenses_key_hash_idx on public.licenses (key_hash);
create index if not exists licenses_machine_id_idx on public.licenses (machine_id);
create index if not exists licenses_issued_by_idx on public.licenses (issued_by);
create index if not exists licenses_owner_id_idx on public.licenses (owner_id);
create index if not exists activations_license_id_idx on public.activations (license_id);
create index if not exists activations_machine_id_idx on public.activations (machine_id);
create index if not exists audit_license_id_idx on public.audit (license_id);
create index if not exists audit_actor_idx on public.audit (actor);
create index if not exists audit_at_idx on public.audit (at desc);

-- ---------------------------------------------------------------------
-- RLS: ligada em TODAS as tabelas.
-- Cliente: só SELECT em licenças ligadas ao seu user_id.
-- Nenhum INSERT/UPDATE/DELETE para anon/authenticated: essas operações
-- acontecem só nas Edge Functions com service_role (que ignora RLS).
-- ---------------------------------------------------------------------
alter table public.profiles   enable row level security;
alter table public.licenses   enable row level security;
alter table public.activations enable row level security;
alter table public.audit      enable row level security;

drop policy if exists "profiles: usuario le seu perfil" on public.profiles;
create policy "profiles: usuario le seu perfil"
  on public.profiles for select to authenticated
  using (user_id = auth.uid());

drop policy if exists "profiles: service_role total" on public.profiles;
create policy "profiles: service_role total"
  on public.profiles for all to service_role
  using (true) with check (true);

drop policy if exists "licencas: vendedor ou dono le" on public.licenses;
create policy "licencas: vendedor ou dono le"
  on public.licenses for select to authenticated
  using (issued_by = auth.uid() or owner_id = auth.uid());

drop policy if exists "licencas: service_role total" on public.licenses;
create policy "licencas: service_role total"
  on public.licenses for all to service_role
  using (true) with check (true);

-- activations e audit: nenhuma política para anon/authenticated.
-- Somente service_role (servidor) as lê e escreve.
drop policy if exists "ativacoes: service_role total" on public.activations;
create policy "ativacoes: service_role total"
  on public.activations for all to service_role
  using (true) with check (true);

drop policy if exists "auditoria: service_role total" on public.audit;
create policy "auditoria: service_role total"
  on public.audit for all to service_role
  using (true) with check (true);

-- ---------------------------------------------------------------------
-- RPC atômica usada por validar-chave.
-- Faz, em uma única transação: conferir limite de ativações ativas
-- (padrão 1), criar/atualizar a ativação e contar uso no máximo a cada
-- 15 minutos. `for update` na licença serializa validações concorrentes.
-- ---------------------------------------------------------------------
create or replace function public.px_registrar_validacao(
  p_license_id uuid,
  p_machine_id text,
  p_now timestamptz,
  p_count_interval interval default interval '15 minutes'
)
returns table (
  allowed boolean,
  reason text,
  usage_count integer,
  first_seen_utc timestamptz,
  last_seen_utc timestamptz,
  last_counted_utc timestamptz
)
language plpgsql
security definer
set search_path = public
as $$
declare
  v_ativa public.activations%rowtype;
  v_ativas integer := 0;
  v_limite integer := 1; -- uma ativação ativa por licença; troca via reset_activation
begin
  perform 1 from public.licenses where id = p_license_id for update;
  if not found then
    return query select false, 'not_found'::text, 0::integer,
                        null::timestamptz, null::timestamptz, null::timestamptz;
    return;
  end if;

  select count(*) into v_ativas
    from public.activations
   where license_id = p_license_id and active;

  select * into v_ativa
    from public.activations
   where license_id = p_license_id and machine_id = p_machine_id
   for update;

  if not found then
    if v_ativas >= v_limite then
      return query select false, 'activation_limit'::text, 0::integer,
                          null::timestamptz, null::timestamptz, null::timestamptz;
      return;
    end if;
    insert into public.activations
      (license_id, machine_id, first_seen_utc, last_seen_utc, last_counted_utc, usage_count, active)
    values
      (p_license_id, p_machine_id, p_now, p_now, p_now, 1, true)
    returning * into v_ativa;
  else
    if not v_ativa.active then
      -- A linha inativa não entra em v_ativas, então pode voltar a ficar ativa.
      if v_ativas >= v_limite then
        return query select false, 'activation_limit'::text, 0::integer,
                            null::timestamptz, null::timestamptz, null::timestamptz;
        return;
      end if;
      update public.activations set active = true where id = v_ativa.id returning * into v_ativa;
    end if;

    if v_ativa.last_counted_utc is null
       or (p_now - v_ativa.last_counted_utc) >= p_count_interval then
      update public.activations
         set usage_count = usage_count + 1,
             last_counted_utc = p_now,
             last_seen_utc = p_now
       where id = v_ativa.id
      returning * into v_ativa;
    else
      -- Dentro da janela de 15 min: só atualiza "visto por último".
      update public.activations
         set last_seen_utc = p_now
       where id = v_ativa.id
      returning * into v_ativa;
    end if;
  end if;

  return query select true, 'ok'::text, v_ativa.usage_count,
                      v_ativa.first_seen_utc, v_ativa.last_seen_utc, v_ativa.last_counted_utc;
end
$$;

comment on function public.px_registrar_validacao(uuid, text, timestamptz, interval) is
  'Registra ativação e conta uso (máx. 1 vez a cada 15 min) com limite atômico de ativações ativas.';

revoke all on function public.px_registrar_validacao(uuid, text, timestamptz, interval) from public, anon, authenticated;
grant execute on function public.px_registrar_validacao(uuid, text, timestamptz, interval) to service_role;
