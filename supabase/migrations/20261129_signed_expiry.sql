-- Guarda a validade original assinada na emissão; nunca alterada por encurtamentos.
alter table public.licenses add column if not exists signed_expires_utc timestamptz;

-- Backfill: para linhas existentes, usar expires_utc atual como referência inicial.
update public.licenses set signed_expires_utc = expires_utc where signed_expires_utc is null;
