/**
 * PURGEX — painel do vendedor.
 *
 * Configure apenas estas duas constantes antes de publicar:
 *   - SUPABASE_URL: URL do projeto Supabase;
 *   - SUPABASE_ANON_KEY: chave anon (pública).
 *
 * NUNCA coloque service_role, WORKER_SECRET ou a chave privada neste arquivo.
 * Qualquer segredo de assinatura existe somente nas Edge Functions do Supabase.
 */
import { createClient } from 'https://esm.sh/@supabase/supabase-js@2';

const SUPABASE_URL = 'https://SEU-PROJETO.supabase.co';
const SUPABASE_ANON_KEY = 'COLOQUE_AQUI_A_CHAVE_ANON_DO_SUPABASE';

const SESSAO_EXPIRADA = 'Sua sessão expirou. Entre novamente.';
const configurado =
  SUPABASE_URL.includes('https://') &&
  !SUPABASE_URL.includes('SEU-PROJETO') &&
  !SUPABASE_ANON_KEY.includes('COLOQUE_AQUI');

const el = {
  loginCard: document.getElementById('loginCard'),
  dashboard: document.getElementById('dashboard'),
  logoutBtn: document.getElementById('logoutBtn'),
  loginForm: document.getElementById('loginForm'),
  issueForm: document.getElementById('issueForm'),
  loginStatus: document.getElementById('loginStatus'),
  issueStatus: document.getElementById('issueStatus'),
  listStatus: document.getElementById('listStatus'),
  email: document.getElementById('emailInput'),
  password: document.getElementById('passwordInput'),
  name: document.getElementById('nameInput'),
  machine: document.getElementById('machineInput'),
  days: document.getElementById('daysInput'),
  generatedKey: document.getElementById('generatedKey'),
  keysBody: document.getElementById('keysBody'),
  loginBtn: document.getElementById('loginBtn'),
  magicLinkBtn: document.getElementById('magicLinkBtn'),
  issueBtn: document.getElementById('issueBtn'),
  copyKeyBtn: document.getElementById('copyKeyBtn'),
  refreshBtn: document.getElementById('refreshBtn'),
};

function setStatus(node, message, kind = '') {
  node.textContent = message || '';
  node.className = `status${kind ? ` ${kind}` : ''}`;
}

function showView(session) {
  const autenticado = Boolean(session);
  el.loginCard.hidden = autenticado;
  el.dashboard.hidden = !autenticado;
  el.logoutBtn.hidden = !autenticado;
}

function pick(row, keys) {
  if (!row || typeof row !== 'object') return null;
  for (const key of keys) {
    const value = row[key];
    if (value !== undefined && value !== null && value !== '') return value;
  }
  return null;
}

function httpStatus(error) {
  const raw =
    error?.status ??
    error?.statusCode ??
    error?.response?.status ??
    error?.context?.status ??
    error?.code;
  const status = Number(raw);
  return Number.isFinite(status) ? status : 0;
}

function isAuthError(error) {
  const status = httpStatus(error);
  const message = String(error?.message ?? '').toLowerCase();
  return (
    status === 401 ||
    status === 403 ||
    message.includes('jwt') ||
    message.includes('expired') ||
    message.includes('unauthorized') ||
    message.includes('forbidden')
  );
}

function handleError(error, statusNode, fallback) {
  if (isAuthError(error)) {
    setStatus(statusNode, SESSAO_EXPIRADA, 'error');
    if (statusNode !== el.loginStatus) setStatus(el.loginStatus, SESSAO_EXPIRADA, 'error');
    showView(null);
    return;
  }
  const message = String(error?.message ?? '').trim();
  setStatus(statusNode, message || fallback, 'error');
}

/** Chama uma Edge Function com o JWT da sessão e extrai mensagens de erro sem vazar tokens. */
async function invoke(name, body) {
  const options = body === undefined ? {} : { body };
  const { data, error } = await supabase.functions.invoke(name, options);
  if (!error) return data;

  let detail = error instanceof Error ? error.message : String(error);
  const context = error?.context;
  if (context && typeof context.json === 'function') {
    try {
      const payload = await context.json();
      if (payload && typeof payload === 'object') {
        detail = String(payload.error ?? payload.message ?? payload.reason ?? detail);
      }
    } catch {
      // Resposta sem corpo JSON: mantém a mensagem original.
    }
  }

  const wrapped = new Error(detail);
  wrapped.status = error?.status ?? context?.status;
  throw wrapped;
}

function extractCode(data) {
  if (typeof data === 'string') return data;
  if (!data || typeof data !== 'object') return '';
  const code = pick(data, ['code', 'key', 'licenseKey', 'license_code', 'chave', 'licenca']);
  if (code) return String(code);
  const inner = pick(data, ['license', 'licenca', 'data']);
  if (inner && typeof inner === 'object') return extractCode(inner);
  return '';
}

function normalizeRows(data) {
  let rows = [];
  if (Array.isArray(data)) rows = data;
  else if (data && typeof data === 'object') {
    for (const key of ['licenses', 'keys', 'items', 'data', 'registros', 'chaves']) {
      if (Array.isArray(data[key])) { rows = data[key]; break; }
    }
  }

  // A Edge Function devolve as ativações dentro de cada licença. Achatar os
  // contadores aqui deixa a tabela mostrar aberturas e último uso de verdade.
  return rows.map((row) => {
    const ativacoes = Array.isArray(row?.activations) ? row.activations : [];
    if (!ativacoes.length) return row;
    const uso = ativacoes.reduce((total, a) => total + (Number(a?.usage_count) || 0), 0);
    const vistos = ativacoes
      .map((a) => a?.last_seen_utc)
      .filter(Boolean)
      .sort();
    return {
      ...row,
      usage_count: uso,
      usageCount: uso,
      last_seen_utc: vistos[vistos.length - 1] ?? null,
      lastSeenUtc: vistos[vistos.length - 1] ?? null,
    };
  });
}

function formatDate(value) {
  if (!value) return '—';
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return String(value);
  return `${new Intl.DateTimeFormat('pt-BR', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    timeZone: 'UTC',
  }).format(date)} UTC`;
}

function formatValidity(row) {
  const value = pick(row, ['expiresUtc', 'expires_utc', 'expiresAt', 'expires_at', 'validade']);
  if (!value) return 'Perpétua';
  if (typeof value === 'string' && /perp|infinit|never/i.test(value)) return 'Perpétua';
  return formatDate(value);
}

function situationLabel(value) {
  const labels = {
    active: 'Ativa',
    ativa: 'Ativa',
    ok: 'Ativa',
    revoked: 'Revogada',
    revogada: 'Revogada',
    expired: 'Expirada',
    expirada: 'Expirada',
    pending: 'Pendente',
  };
  return labels[String(value).toLowerCase()] ?? String(value);
}

function situationOf(row) {
  const status = pick(row, ['status', 'situacao', 'situação']);
  if (status) return situationLabel(status);
  if (pick(row, ['revokedAt', 'revoked_at', 'revogadaEm'])) return 'Revogada';
  if (row.revoked === true || row.isRevoked === true) return 'Revogada';
  const expires = pick(row, ['expiresUtc', 'expires_utc', 'expiresAt', 'expires_at', 'validade']);
  if (expires && new Date(expires).getTime() < Date.now()) return 'Expirada';
  return 'Ativa';
}

function cell(row, keys, className = '') {
  const td = document.createElement('td');
  const value = pick(row, keys);
  td.textContent = value === null ? '—' : String(value);
  if (className) td.className = className;
  return td;
}

function renderKeys(rows) {
  el.keysBody.replaceChildren();

  if (!rows.length) {
    const tr = document.createElement('tr');
    const td = document.createElement('td');
    td.colSpan = 7;
    td.className = 'muted';
    td.textContent = 'Nenhuma chave emitida ainda.';
    tr.append(td);
    el.keysBody.append(tr);
    return;
  }

  for (const row of rows) {
    const tr = document.createElement('tr');
    tr.append(
      cell(row, ['name', 'holderName', 'holder_name', 'cliente', 'customer']),
      cell(row, ['machineId', 'machine_id', 'maquina', 'máquina'], 'mono'),
    );

    const validity = document.createElement('td');
    validity.textContent = formatValidity(row);
    tr.append(validity);

    const usage = pick(row, ['usage_count', 'usageCount', 'aberturas', 'activationsCount']);
    const usageCell = document.createElement('td');
    usageCell.textContent = usage === null ? '0' : String(usage);
    tr.append(usageCell);

    const lastUsed = document.createElement('td');
    lastUsed.textContent = formatDate(
      pick(row, [
        'lastUsedUtc',
        'last_used_utc',
        'lastSeenUtc',
        'last_seen_utc',
        'ultimoUso',
        'últimoUso',
      ]),
    );
    tr.append(lastUsed);

    const situation = situationOf(row);
    const situationCell = document.createElement('td');
    const badge = document.createElement('span');
    badge.className = `badge${situation === 'Ativa' ? ' badge--ok' : ' badge--warn'}`;
    badge.textContent = situation;
    situationCell.append(badge);
    tr.append(situationCell);

    const actions = document.createElement('td');
    const revokeBtn = document.createElement('button');
    revokeBtn.type = 'button';
    revokeBtn.className = 'button button--danger button--small';
    revokeBtn.textContent = 'REVOGAR';

    const licenseId = pick(row, ['id', 'licenseId', 'license_id']);
    const keyHash = pick(row, ['keyHash', 'key_hash', 'hash']);
    const revoked = situation === 'Revogada';
    revokeBtn.disabled = revoked || (!licenseId && !keyHash);
    if (!revoked && (licenseId || keyHash)) {
      revokeBtn.addEventListener('click', () => revoke({ licenseId, keyHash }, revokeBtn));
    }
    actions.append(revokeBtn);
    tr.append(actions);

    el.keysBody.append(tr);
  }
}

async function loadKeys(notice = '') {
  setStatus(el.listStatus, 'Carregando chaves...');
  try {
    const data = await invoke('painel-dados');
    const rows = normalizeRows(data);
    renderKeys(rows);
    setStatus(
      el.listStatus,
      notice || (rows.length ? '' : 'Nenhuma chave emitida ainda.'),
      notice ? 'ok' : '',
    );
  } catch (error) {
    handleError(error, el.listStatus, 'Não foi possível carregar as chaves.');
  }
}

async function revoke(ids, button) {
  const body = { action: 'revoke' };
  if (ids.licenseId) body.licenseId = ids.licenseId;
  if (ids.keyHash) body.keyHash = ids.keyHash;

  button.disabled = true;
  setStatus(el.listStatus, 'Revogando chave...');
  try {
    await invoke('administrar', body);
    await loadKeys('Chave revogada.');
  } catch (error) {
    handleError(error, el.listStatus, 'Não foi possível revogar a chave.');
    button.disabled = false;
  }
}

async function login(event) {
  event.preventDefault();
  const email = el.email.value.trim();
  const password = el.password.value;
  if (!email || !password) {
    setStatus(el.loginStatus, 'Preencha e-mail e senha.', 'error');
    return;
  }

  el.loginBtn.disabled = true;
  setStatus(el.loginStatus, 'Entrando...');
  try {
    const { data, error } = await supabase.auth.signInWithPassword({ email, password });
    if (error) throw error;
    setStatus(el.loginStatus, 'Sessão iniciada.', 'ok');
    if (data?.session) showView(data.session);
  } catch (error) {
    handleError(error, el.loginStatus, 'Não foi possível entrar. Confira e-mail e senha.');
  } finally {
    el.loginBtn.disabled = false;
  }
}

async function sendMagicLink() {
  const email = el.email.value.trim();
  if (!email) {
    setStatus(el.loginStatus, 'Informe seu e-mail para receber o magic link.', 'error');
    return;
  }

  el.magicLinkBtn.disabled = true;
  setStatus(el.loginStatus, 'Enviando magic link...');
  try {
    const { error } = await supabase.auth.signInWithOtp({
      email,
      options: { emailRedirectTo: window.location.href },
    });
    if (error) throw error;
    setStatus(el.loginStatus, 'Magic link enviado. Verifique seu e-mail.', 'ok');
  } catch (error) {
    handleError(error, el.loginStatus, 'Não foi possível enviar o magic link.');
  } finally {
    el.magicLinkBtn.disabled = false;
  }
}

async function issueKey(event) {
  event.preventDefault();
  const body = {
    name: el.name.value.trim(),
    machineId: el.machine.value.trim(),
    days: Number(el.days.value),
  };
  if (!body.name || !body.machineId || el.days.value.trim() === '') {
    setStatus(el.issueStatus, 'Preencha nome e ID da máquina.', 'error');
    return;
  }
  if (!Number.isInteger(body.days) || body.days < 0) {
    setStatus(el.issueStatus, 'Informe um prazo válido em dias (0 = perpétua).', 'error');
    return;
  }

  el.issueBtn.disabled = true;
  setStatus(el.issueStatus, 'Gerando chave...');
  try {
    const data = await invoke('emitir-chave', body);
    const code = extractCode(data);
    if (!code) throw new Error('A chave foi emitida, mas o código não veio na resposta.');
    el.generatedKey.value = code;
    setStatus(el.issueStatus, 'Chave gerada. Copie e envie ao cliente.', 'ok');
    await loadKeys();
  } catch (error) {
    handleError(error, el.issueStatus, 'Não foi possível gerar a chave.');
  } finally {
    el.issueBtn.disabled = false;
  }
}

async function copyKey() {
  const code = el.generatedKey.value.trim();
  if (!code) {
    setStatus(el.issueStatus, 'Gere uma chave antes de copiar.', 'error');
    return;
  }
  try {
    await navigator.clipboard.writeText(code);
    setStatus(el.issueStatus, 'Código copiado.', 'ok');
  } catch {
    setStatus(el.issueStatus, 'Não foi possível copiar. Selecione o código e copie manualmente.', 'error');
  }
}

let supabase = null;
let ultimaCarga = false;

function applySession(session) {
  const autenticado = Boolean(session);
  showView(session);
  if (autenticado && !ultimaCarga) {
    ultimaCarga = true;
    loadKeys();
  }
  if (!autenticado) {
    ultimaCarga = false;
    el.generatedKey.value = '';
    el.keysBody.replaceChildren();
  }
}

async function signOut() {
  const { error } = await supabase.auth.signOut();
  if (error) {
    setStatus(el.loginStatus, 'Não foi possível sair.', 'error');
    return;
  }
  setStatus(el.loginStatus, 'Sessão encerrada.');
}

async function init() {
  if (!configurado) {
    document.querySelectorAll('input, textarea, button').forEach((node) => {
      node.disabled = true;
    });
    const aviso = 'Configure SUPABASE_URL e SUPABASE_ANON_KEY no topo de app.js.';
    setStatus(el.loginStatus, aviso, 'error');
    setStatus(el.issueStatus, aviso, 'error');
    setStatus(el.listStatus, aviso, 'error');
    return;
  }

  supabase = createClient(SUPABASE_URL, SUPABASE_ANON_KEY, {
    auth: {
      storage: window.localStorage,
      storageKey: 'purgex-painel-auth',
      persistSession: true,
      autoRefreshToken: true,
      detectSessionInUrl: true,
    },
  });

  el.loginForm.addEventListener('submit', login);
  el.issueForm.addEventListener('submit', issueKey);
  el.magicLinkBtn.addEventListener('click', sendMagicLink);
  el.copyKeyBtn.addEventListener('click', copyKey);
  el.refreshBtn.addEventListener('click', () => loadKeys());
  el.logoutBtn.addEventListener('click', signOut);

  supabase.auth.onAuthStateChange((_event, session) => {
    applySession(session);
  });

  const { data } = await supabase.auth.getSession();
  applySession(data?.session ?? null);
}

init();
