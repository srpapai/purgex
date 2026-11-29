/**
 * PURGEX — painel do vendedor.
 *
 * Configure apenas estas duas constantes antes de publicar:
 *   - SUPABASE_URL: URL do projeto Supabase;
 *   - SUPABASE_ANON_KEY: chave pública (anon/publishable) do Supabase.
 *
 * NUNCA coloque service_role, WORKER_SECRET ou a chave privada neste arquivo.
 * Qualquer segredo de assinatura existe somente nas Edge Functions do Supabase.
 */
// O SDK do Supabase é carregado sob demanda em init(): o parsing do painel não
// espera a rede e a página já pinta antes do bundle remoto (code splitting).
let createClient = null;

const SUPABASE_URL = 'https://glvldfmsbkroeqkeyrac.supabase.co';
const SUPABASE_ANON_KEY = 'sb_publishable_Db33ZxwmBh0UilpqlOR8uw_w-9pjfP6';

const SESSAO_EXPIRADA = 'Sua sessão expirou. Entre novamente.';
const configurado =
  SUPABASE_URL.includes('https://') &&
  !SUPABASE_URL.includes('SEU-PROJETO') &&
  !SUPABASE_ANON_KEY.includes('COLOQUE_AQUI');

const el = {
  loginCard: document.getElementById('loginCard'),
  dashboard: document.getElementById('dashboard'),
  logoutBtn: document.getElementById('logoutBtn'),
  topbarStatus: document.querySelector('[data-topbar-status]'),
  loginForm: document.getElementById('loginForm'),
  issueForm: document.getElementById('issueForm'),
  loginStatus: document.getElementById('loginStatus'),
  issueStatus: document.getElementById('issueStatus'),
  listStatus: document.getElementById('listStatus'),
  activeStatus: document.getElementById('activeStatus'),
  exportKeysBtn: document.getElementById('exportKeysBtn'),
  exportActiveBtn: document.getElementById('exportActiveBtn'),
  exportRecentBtn: document.getElementById('exportRecentBtn'),
  email: document.getElementById('emailInput'),
  password: document.getElementById('passwordInput'),
  name: document.getElementById('nameInput'),
  machine: document.getElementById('machineInput'),
  days: document.getElementById('daysInput'),
  generatedKey: document.getElementById('generatedKey'),
  keysBody: document.getElementById('keysBody'),
  activeBody: document.getElementById('activeBody'),
  recentBody: document.getElementById('recentBody'),
  filterInput: document.getElementById('filterInput'),
  statKeys: document.getElementById('statKeys'),
  statActive: document.getElementById('statActive'),
  statMachines: document.getElementById('statMachines'),
  statOpens: document.getElementById('statOpens'),
  statLast: document.getElementById('statLast'),
  rateValue: document.getElementById('rateValue'),
  rateFill: document.getElementById('rateFill'),
  activityTitle: document.getElementById('activityTitle'),
  activityCount: document.getElementById('activityCount'),
  activityBars: document.getElementById('activityBars'),
  idleCount: document.getElementById('idleCount'),
  idleList: document.getElementById('idleList'),
  expiringCount: document.getElementById('expiringCount'),
  expiringList: document.querySelector('[data-expiring-list]'),
  loginBtn: document.getElementById('loginBtn'),
  magicLinkBtn: document.getElementById('magicLinkBtn'),
  mfaPanel: document.getElementById('mfaPanel'),
  mfaForm: document.getElementById('mfaForm'),
  mfaTitle: document.getElementById('mfaTitle'),
  mfaHint: document.getElementById('mfaHint'),
  mfaQr: document.getElementById('mfaQr'),
  mfaCode: document.getElementById('mfaCode'),
  mfaStatus: document.getElementById('mfaStatus'),
  mfaSubmitBtn: document.getElementById('mfaSubmitBtn'),
  mfaEnrollBtn: document.getElementById('mfaEnrollBtn'),
  mfaCancelBtn: document.getElementById('mfaCancelBtn'),
  mfaManageBtn: document.getElementById('mfaManageBtn'),
  issueBtn: document.getElementById('issueBtn'),
  copyKeyBtn: document.getElementById('copyKeyBtn'),
  refreshBtn: document.getElementById('refreshBtn'),
  refreshTopBtn: document.getElementById('refreshTopBtn'),
};

// Mascote byte: o elemento vem do HTML e o componente vem de CDN. Se o CDN
// falhar, ele não registra e setAttribute nele é inofensivo — o painel segue funcionando.
const adminMascot = document.getElementById('adminMascot');
function setMascotState(state) {
  if (adminMascot && typeof adminMascot.setAttribute === 'function') {
    adminMascot.setAttribute('state', state);
  }
}

const SETE_DIAS = 7 * 86400000;

// Formatos e valores derivados são cacheados: a renderização acontece a cada
// tecla da busca e a cada ordenação, então recriar Intl/Date por linha custava caro.
const FORMATADOR_DATA = new Intl.DateTimeFormat('pt-BR', {
  day: '2-digit',
  month: '2-digit',
  year: 'numeric',
  hour: '2-digit',
  minute: '2-digit',
  timeZone: 'UTC',
});
const SITUACOES = Object.freeze({
  active: 'Ativa', ativa: 'Ativa', ok: 'Ativa',
  revoked: 'Revogada', revogada: 'Revogada',
  expired: 'Expirada', expirada: 'Expirada',
  pending: 'Pendente', inactive: 'Inativa', inativa: 'Inativa',
});
const cacheDatas = new Map();
const cacheFormatos = new Map();
const cacheMinusculas = new Map();
const cacheLinhas = new WeakMap();
const LIMITE_CACHE = 4000;

function emCache(map, key, make) {
  if (map.has(key)) return map.get(key);
  const value = make();
  if (map.size >= LIMITE_CACHE) map.clear();
  map.set(key, value);
  return value;
}

function debounce(fn, espera = 140) {
  let timer = null;
  return (...args) => {
    if (timer) clearTimeout(timer);
    timer = setTimeout(() => {
      timer = null;
      fn(...args);
    }, espera);
  };
}

const state = {
  rows: [],
  activations: [],
  period: 30,
  situation: '',
  sort: {
    keys: { key: '', dir: 1 },
    activations: { key: 'last', dir: -1 },
  },
};

// MFA é opt-in: sem fator inscrito, o fluxo continua exatamente como antes.
let mfaMode = ''; // '' | 'challenge' | 'enroll'
let mfaFactorId = '';
let aplicandoSessao = false;

function setStatus(node, message, kind = '') {
  node.textContent = message || '';
  node.className = `status${kind ? ` ${kind}` : ''}`;
}

function showView(session) {
  const autenticado = Boolean(session);
  el.loginCard.hidden = autenticado;
  el.dashboard.hidden = !autenticado;
  el.logoutBtn.hidden = !autenticado;
  el.mfaManageBtn.hidden = !autenticado;
}

function closeMfaPanel() {
  mfaMode = '';
  mfaFactorId = '';
  el.mfaPanel.hidden = true;
  el.loginForm.hidden = false;
  el.mfaQr.replaceChildren();
}

function revealDashboard(session) {
  closeMfaPanel();
  showView(session);
  if (session && !ultimaCarga) {
    ultimaCarga = true;
    loadKeys();
  }
}

async function maybeRequireMfa(session) {
  if (!session) return false;
  try {
    const { data: assurance } = await supabase.auth.mfa.getAuthenticatorAssuranceLevel();
    if (assurance?.currentLevel === 'aal2') {
      closeMfaPanel();
      return false;
    }
    const { data: factors } = await supabase.auth.mfa.listFactors();
    const verified = (factors?.totp ?? []).find((factor) => factor.status === 'verified');
    if (!verified) {
      closeMfaPanel();
      return false;
    }
    mfaMode = 'challenge';
    mfaFactorId = verified.id;
    el.loginCard.hidden = false;
    el.dashboard.hidden = true;
    el.mfaPanel.hidden = false;
    el.loginForm.hidden = true;
    el.mfaTitle.textContent = 'Verificação em duas etapas';
    el.mfaHint.textContent = 'Digite o código de 6 dígitos do seu autenticador para entrar.';
    el.mfaQr.hidden = true;
    el.mfaEnrollBtn.hidden = true;
    el.mfaCancelBtn.hidden = false;
    el.mfaCode.value = '';
    setStatus(el.mfaStatus, '');
    el.mfaCode.focus();
    return true;
  } catch {
    // Indisponibilidade da API de MFA não tranca o painel.
    closeMfaPanel();
    return false;
  }
}

async function enrollMfa() {
  el.mfaManageBtn.disabled = true;
  el.mfaEnrollBtn.disabled = true;
  try {
    const { data, error } = await supabase.auth.mfa.enroll({ factorType: 'totp' });
    if (error) throw error;
    const totp = data?.totp;
    if (!totp) throw new Error('O autenticador não devolveu os dados de inscrição.');
    mfaMode = 'enroll';
    mfaFactorId = data.id;
    el.loginCard.hidden = false;
    el.dashboard.hidden = true;
    el.mfaPanel.hidden = false;
    el.loginForm.hidden = true;
    el.mfaTitle.textContent = 'Ativar verificação em duas etapas';
    el.mfaHint.textContent = `Escaneie o QR ou digite a chave ${totp.secret} no autenticador; depois confirme com o código de 6 dígitos.`;
    el.mfaQr.replaceChildren();
    if (totp.qr_code) el.mfaQr.innerHTML = totp.qr_code;
    el.mfaQr.hidden = !totp.qr_code;
    el.mfaEnrollBtn.hidden = true;
    el.mfaCancelBtn.hidden = false;
    el.mfaCode.value = '';
    setStatus(el.mfaStatus, '');
    el.mfaCode.focus();
  } catch (error) {
    handleError(error, el.mfaStatus, 'Não foi possível iniciar a inscrição em 2FA.');
  } finally {
    el.mfaManageBtn.disabled = false;
    el.mfaEnrollBtn.disabled = false;
  }
}

async function manageMfa() {
  try {
    const { data } = await supabase.auth.mfa.listFactors();
    if ((data?.totp ?? []).some((factor) => factor.status === 'verified')) {
      setStatus(el.topbarStatus, 'Já existe um autenticador ativado nesta conta.', 'ok');
      return;
    }
    await enrollMfa();
  } catch (error) {
    handleError(error, el.topbarStatus, 'Não foi possível consultar a verificação em duas etapas.');
  }
}

async function submitMfa(event) {
  event.preventDefault();
  if (!mfaMode || !mfaFactorId) return;
  const code = el.mfaCode.value.replace(/\D/g, '').slice(0, 6);
  if (code.length !== 6) {
    setStatus(el.mfaStatus, 'Digite os 6 dígitos do autenticador.', 'error');
    return;
  }
  el.mfaSubmitBtn.disabled = true;
  setStatus(el.mfaStatus, 'Verificando...');
  try {
    const { data: challenge, error: challengeError } = await supabase.auth.mfa.challenge({ factorId: mfaFactorId });
    if (challengeError) throw challengeError;
    const { error: verifyError } = await supabase.auth.mfa.verify({
      factorId: mfaFactorId,
      challengeId: challenge.id,
      code,
    });
    if (verifyError) throw verifyError;
    const { data } = await supabase.auth.getSession();
    const ativou = mfaMode === 'enroll';
    revealDashboard(data?.session ?? null);
    setMascotState('done');
    if (ativou) setStatus(el.topbarStatus, 'Verificação em duas etapas ativada.', 'ok');
  } catch {
    setStatus(el.mfaStatus, 'Código inválido ou expirado. Tente novamente.', 'error');
    setMascotState('attention');
  } finally {
    el.mfaSubmitBtn.disabled = false;
  }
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
  // Qualquer erro (mfa_required, 4xx/5xx, rede) coloca o mascote em atenção.
  setMascotState('attention');
  if (String(error?.message ?? '').toLowerCase().includes('mfa_required')) {
    setStatus(statusNode, 'Confirme o autenticador para continuar.', 'error');
    setStatus(el.mfaStatus, 'Confirme o autenticador para continuar.', 'error');
    void (async () => {
      const { data } = await supabase.auth.getSession();
      if (!data?.session) return;
      const bloqueado = await maybeRequireMfa(data.session);
      if (!bloqueado) await enrollMfa();
    })().catch(() => {
      setStatus(el.mfaStatus, 'Não foi possível iniciar a verificação em duas etapas.', 'error');
    });
    return;
  }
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
  // contadores aqui deixa as tabelas mostrarem aberturas e último uso de verdade.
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

function dateValue(value) {
  if (!value) return null;
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value;
  return emCache(cacheDatas, String(value), () => {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? null : date;
  });
}

function formatDate(value) {
  if (!value) return '—';
  return emCache(cacheFormatos, String(value), () => {
    const date = dateValue(value);
    if (!date) return String(value);
    return `${FORMATADOR_DATA.format(date)} UTC`;
  });
}

function formatValidity(row) {
  const value = dadosLinha(row).validade;
  if (!value) return 'Perpétua';
  if (typeof value === 'string' && /perp|infinit|never/i.test(value)) return 'Perpétua';
  return formatDate(value);
}

function situationLabel(value) {
  const texto = String(value ?? '');
  return SITUACOES[texto.toLowerCase()] ?? texto;
}

// Campos derivados são calculados uma vez por objeto (WeakMap não retém linhas
// antigas após recarregar) e reaproveitados por filtro, ordenação e tabela.
function dadosLinha(row) {
  if (!row || typeof row !== 'object') return {};
  let dados = cacheLinhas.get(row);
  if (dados) return dados;
  const status = pick(row, ['status', 'situacao', 'situação']);
  dados = {
    nome: pick(row, ['name', 'holderName', 'holder_name', 'cliente', 'customer']),
    chave: pick(row, ['key_hash_prefix', 'keyHashPrefix', 'hash']),
    maquina: pick(row, ['machineId', 'machine_id', 'maquina', 'máquina']),
    emitida: pick(row, ['issuedAt', 'issued_at', 'emitidaEm']),
    validade: pick(row, ['expiresUtc', 'expires_utc', 'expiresAt', 'expires_at', 'validade']),
    uso: Number(pick(row, ['usage_count', 'usageCount', 'aberturas', 'activationsCount'])) || 0,
    id: pick(row, ['id', 'licenseId', 'license_id']),
    hashChave: pick(row, ['keyHash', 'key_hash', 'hash']),
    situacaoFixa: status ? situationLabel(status) : '',
    revogada: Boolean(pick(row, ['revokedAt', 'revoked_at', 'revogadaEm'])) || row.revoked === true || row.isRevoked === true,
  };
  cacheLinhas.set(row, dados);
  return dados;
}

function situationOf(row) {
  const dados = dadosLinha(row);
  if (dados.situacaoFixa) return dados.situacaoFixa;
  if (dados.revogada) return 'Revogada';
  const validade = dados.validade && dateValue(dados.validade);
  return validade && validade.getTime() < Date.now() ? 'Expirada' : 'Ativa';
}

function licenseIsLive(row) {
  return situationOf(row) === 'Ativa';
}

function flattenActivations(rows) {
  return rows.flatMap((row) => {
    const ativacoes = Array.isArray(row?.activations) ? row.activations : [];
    return ativacoes.map((a) => ({
      license_id: pick(row, ['id', 'licenseId', 'license_id']),
      key_hash_prefix: pick(row, ['key_hash_prefix', 'keyHashPrefix']),
      holder_name: pick(row, ['name', 'holderName', 'holder_name', 'cliente', 'customer']),
      machine_id: pick(a, ['machine_id', 'machineId', 'maquina', 'máquina']),
      usage_count: Number(pick(a, ['usage_count', 'usageCount', 'aberturas'])) || 0,
      first_seen_utc: pick(a, ['first_seen_utc', 'firstSeenUtc']),
      last_seen_utc: pick(a, ['last_seen_utc', 'lastSeenUtc']),
      last_counted_utc: pick(a, ['last_counted_utc', 'lastCountedUtc']),
      active: a?.active !== false,
      row,
    }));
  });
}

function activationSituation(a) {
  const situacao = situationOf(a.row);
  if (situacao !== 'Ativa') return situacao;
  if (!a.active) return 'Inativa';
  const visto = dateValue(a.last_seen_utc);
  if (visto && Date.now() - visto.getTime() < 24 * 60 * 60 * 1000) return 'Ativa hoje';
  return 'Ativa';
}

function badgeClass(situacao) {
  if (situacao === 'Ativa' || situacao === 'Ativa hoje') return 'badge badge--ok';
  if (situacao === 'Inativa') return 'badge badge--off';
  return 'badge badge--warn';
}

function minusculas(value) {
  const texto = String(value ?? '');
  return emCache(cacheMinusculas, texto, () => texto.toLocaleLowerCase('pt-BR'));
}

function termo() {
  return minusculas(el.filterInput?.value ?? '').trim();
}

function matches(value, needle) {
  return !needle || minusculas(value).includes(needle);
}

function expiresWithin(row, days) {
  const data = dateValue(dadosLinha(row).validade);
  return Boolean(data && data.getTime() <= Date.now() + days * 86400000);
}

function filteredKeys() {
  const needle = termo();
  return state.rows.filter((row) => {
    const dados = dadosLinha(row);
    const situacao = situationOf(row);
    if (state.situation === 'Ativa' && situacao !== 'Ativa') return false;
    if (state.situation === 'Revogada' && situacao !== 'Revogada') return false;
    if (state.situation === 'Expirando' && !(situacao === 'Ativa' && expiresWithin(row, 7))) return false;
    return matches(dados.nome, needle) || matches(dados.maquina, needle) || matches(dados.chave, needle);
  });
}

function filteredActivations() {
  const needle = termo();
  return state.activations.filter((a) =>
    matches(a.holder_name, needle) || matches(a.machine_id, needle) || matches(a.key_hash_prefix, needle),
  );
}

function keySortValue(row, key) {
  const dados = dadosLinha(row);
  switch (key) {
    case 'name': return dados.nome;
    case 'key': return dados.chave;
    case 'machine': return dados.maquina;
    case 'issued': return dados.emitida;
    case 'validity': return dados.validade;
    case 'usage': return dados.uso;
    case 'situation': return situationOf(row);
    default: return null;
  }
}

function activationSortValue(a, key) {
  switch (key) {
    case 'name': return a.holder_name;
    case 'machine': return a.machine_id;
    case 'first': return a.first_seen_utc;
    case 'last': return a.last_seen_utc;
    case 'usage': return a.usage_count;
    case 'situation': return activationSituation(a);
    default: return null;
  }
}

function compareValues(left, right, dir) {
  if (left === right) return 0;
  if (left === null || left === undefined) return 1;
  if (right === null || right === undefined) return -1;
  if (typeof left === 'number' && typeof right === 'number') return (left - right) * dir;
  const a = dateValue(left);
  const b = dateValue(right);
  if (a && b) return (a.getTime() - b.getTime()) * dir;
  return String(left).localeCompare(String(right), 'pt-BR') * dir;
}

function sortRows(list, table, valueOf) {
  const cfg = state.sort[table];
  if (!cfg || !cfg.key) return list;
  return list.slice().sort((left, right) =>
    compareValues(valueOf(left, cfg.key), valueOf(right, cfg.key), cfg.dir));
}

function cell(row, keys, className = '') {
  const td = document.createElement('td');
  const value = pick(row, keys);
  td.textContent = value === null ? '—' : String(value);
  if (className) td.className = className;
  return td;
}

function badge(situacao) {
  const span = document.createElement('span');
  span.className = badgeClass(situacao);
  span.textContent = situacao;
  return span;
}

function emptyRow(body, colspan, message) {
  const tr = document.createElement('tr');
  const td = document.createElement('td');
  td.colSpan = colspan;
  td.className = 'muted';
  td.textContent = message;
  tr.append(td);
  body.replaceChildren(tr);
}

// Skeleton substitui o texto "Carregando…" sem criar spinners nem novos IDs.
function skeletonRows(body, colspan, quantidade = 6) {
  const fragmento = document.createDocumentFragment();
  for (let i = 0; i < quantidade; i += 1) {
    const tr = document.createElement('tr');
    tr.className = 'skel-row';
    const td = document.createElement('td');
    td.colSpan = colspan;
    const linha = document.createElement('span');
    linha.className = 'skel-line';
    linha.style.setProperty('--skel-largura', `${48 + ((i * 17) % 42)}%`);
    td.append(linha);
    tr.append(td);
    fragmento.append(tr);
  }
  body.replaceChildren(fragmento);
}

function utcDay(value) {
  const date = dateValue(value);
  if (!date) return null;
  return Date.UTC(date.getUTCFullYear(), date.getUTCMonth(), date.getUTCDate());
}

function renderOverview(ativos) {
  const rows = state.rows;
  const total = rows.length;
  const percentual = total ? (ativos.length / total) * 100 : 0;
  el.rateValue.textContent = total ? `${Math.round(percentual)}%` : '—';
  el.rateFill.style.width = `${percentual}%`;

  // Atividade: agrupa as maquinas vistas por dia (7/30) ou por mes (12 meses).
  const porMes = state.period === 0;
  const totalBuckets = porMes ? 12 : state.period;
  const buckets = new Map();
  for (let i = 0; i < totalBuckets; i += 1) buckets.set(i, 0);

  const agora = new Date();
  const hoje = Date.UTC(agora.getUTCFullYear(), agora.getUTCMonth(), agora.getUTCDate());
  for (const ativacao of state.activations) {
    const visto = dateValue(ativacao.last_seen_utc);
    if (!visto) continue;
    if (porMes) {
      const meses = (agora.getUTCFullYear() - visto.getUTCFullYear()) * 12
        + agora.getUTCMonth() - visto.getUTCMonth();
      if (meses >= 0 && meses < totalBuckets) {
        const indice = totalBuckets - 1 - meses;
        buckets.set(indice, buckets.get(indice) + 1);
      }
    } else {
      const vistoDia = utcDay(visto);
      const dias = Math.round((hoje - vistoDia) / 86400000);
      if (dias >= 0 && dias < totalBuckets) {
        const indice = totalBuckets - 1 - dias;
        buckets.set(indice, buckets.get(indice) + 1);
      }
    }
  }

  const valores = Array.from(buckets.values());
  const maximo = Math.max(1, ...valores);
  el.activityTitle.textContent = porMes
    ? 'Máquinas vistas nos últimos 12 meses'
    : `Máquinas vistas nos últimos ${state.period} dias`;
  el.activityCount.textContent = String(valores.reduce((soma, n) => soma + n, 0));
  el.activityBars.replaceChildren();
  for (const valor of valores) {
    const barra = document.createElement('i');
    barra.style.height = `${Math.max(4, Math.round((valor / maximo) * 100))}%`;
    barra.title = `${valor} ativação${valor === 1 ? '' : 'ões'}`;
    el.activityBars.append(barra);
  }

  const limiteOcioso = Date.now() - SETE_DIAS;
  const ociosos = state.activations
    .filter((a) => {
      const visto = dateValue(a.last_seen_utc);
      return visto && visto.getTime() < limiteOcioso;
    })
    .sort((a, b) => String(a.last_seen_utc ?? '').localeCompare(String(b.last_seen_utc ?? '')));
  el.idleCount.textContent = String(ociosos.length);
  el.idleList.replaceChildren();
  if (!ociosos.length) {
    const item = document.createElement('li');
    item.className = 'muted';
    item.textContent = 'Nenhuma máquina parada há 7 dias.';
    el.idleList.append(item);
  } else {
    for (const a of ociosos.slice(0, 3)) {
      const item = document.createElement('li');
      item.textContent = `${a.holder_name ?? '—'} · ${a.machine_id ?? '—'}`;
      item.title = `Última abertura: ${formatDate(a.last_seen_utc)}`;
      el.idleList.append(item);
    }
  }

  const expirando = rows.filter((row) => licenseIsLive(row) && expiresWithin(row, 7));
  el.expiringCount.textContent = String(expirando.length);
  el.expiringList.replaceChildren();
  if (!expirando.length) {
    const item = document.createElement('li');
    item.className = 'muted';
    item.textContent = 'Nenhuma licença expira em 7 dias.';
    el.expiringList.append(item);
  } else {
    for (const row of expirando.slice(0, 3)) {
      const item = document.createElement('li');
      item.textContent = `${pick(row, ['name', 'holderName', 'holder_name', 'cliente', 'customer']) ?? '—'} · ${formatValidity(row)}`;
      item.title = `Validade: ${formatValidity(row)}`;
      el.expiringList.append(item);
    }
  }
}

function renderSummary() {
  const rows = state.rows;
  const ativos = rows.filter(licenseIsLive);
  const maquinas = state.activations.filter((a) => a.active && licenseIsLive(a.row)).length;
  const aberturas = state.activations.reduce((total, a) => total + a.usage_count, 0);
  const vistos = state.activations
    .map((a) => a.last_seen_utc)
    .filter(Boolean)
    .sort();

  el.statKeys.textContent = String(rows.length);
  el.statActive.textContent = String(ativos.length);
  el.statMachines.textContent = String(maquinas);
  el.statOpens.textContent = String(aberturas);
  el.statLast.textContent = formatDate(vistos[vistos.length - 1] ?? null);
  renderOverview(ativos);
}

function renderKeys() {
  const rows = sortRows(filteredKeys(), 'keys', keySortValue);
  if (!rows.length) {
    emptyRow(el.keysBody, 8, state.rows.length ? 'Nenhuma chave corresponde à busca.' : 'Nenhuma chave emitida ainda.');
    return;
  }

  el.keysBody.replaceChildren();
  const fragmento = document.createDocumentFragment();
  for (const row of rows) {
    const dados = dadosLinha(row);
    const tr = document.createElement('tr');
    const nome = cell(dados, ['nome']);
    const chave = cell(dados, ['chave'], 'mono');
    const maquina = cell(dados, ['maquina'], 'mono');
    tr.append(nome, chave, maquina);

    const emitida = document.createElement('td');
    emitida.textContent = formatDate(dados.emitida);
    tr.append(emitida);

    const validity = document.createElement('td');
    validity.textContent = formatValidity(row);
    tr.append(validity);

    const usageCell = document.createElement('td');
    usageCell.textContent = String(dados.uso);
    tr.append(usageCell);

    const situation = situationOf(row);
    const situationCell = document.createElement('td');
    situationCell.append(badge(situation));
    tr.append(situationCell);

    const actions = document.createElement('td');
    actions.className = 'actions-cell';

    const regenBtn = document.createElement('button');
    regenBtn.type = 'button';
    regenBtn.className = 'button button--outline button--small';
    regenBtn.textContent = 'REGENERAR';
    regenBtn.addEventListener('click', () => regenerateKey(row, regenBtn));

    const revokeBtn = document.createElement('button');
    revokeBtn.type = 'button';
    revokeBtn.className = 'button button--danger button--small';
    revokeBtn.textContent = 'REVOGAR';

    const revoked = situation === 'Revogada';
    revokeBtn.disabled = revoked || (!dados.id && !dados.hashChave);
    if (!revoked && (dados.id || dados.hashChave)) {
      revokeBtn.addEventListener('click', () => revoke({ licenseId: dados.id, keyHash: dados.hashChave }, revokeBtn, row));
    }
    actions.append(regenBtn, revokeBtn);
    tr.append(actions);

    fragmento.append(tr);
  }
  el.keysBody.append(fragmento);
}

function renderActivations() {
  const ativacoes = sortRows(filteredActivations(), 'activations', activationSortValue);

  if (!ativacoes.length) {
    emptyRow(
      el.activeBody,
      7,
      state.activations.length ? 'Nenhuma ativação corresponde à busca.' : 'Nenhuma ativação registrada.',
    );
    return;
  }

  el.activeBody.replaceChildren();
  const fragmento = document.createDocumentFragment();
  for (const a of ativacoes) {
    const tr = document.createElement('tr');
    const nome = document.createElement('td');
    nome.textContent = a.holder_name ?? '—';
    tr.append(nome);

    const maquina = document.createElement('td');
    maquina.className = 'mono';
    maquina.textContent = a.machine_id ?? '—';
    tr.append(maquina);

    const primeira = document.createElement('td');
    primeira.textContent = formatDate(a.first_seen_utc);
    tr.append(primeira);

    const ultima = document.createElement('td');
    ultima.textContent = formatDate(a.last_seen_utc);
    tr.append(ultima);

    const aberturas = document.createElement('td');
    aberturas.textContent = String(a.usage_count);
    tr.append(aberturas);

    const situacao = activationSituation(a);
    const situacaoCell = document.createElement('td');
    situacaoCell.append(badge(situacao));
    tr.append(situacaoCell);

    const actions = document.createElement('td');
    const liberarBtn = document.createElement('button');
    liberarBtn.type = 'button';
    liberarBtn.className = 'button button--outline button--small';
    liberarBtn.textContent = 'LIBERAR';
    liberarBtn.disabled = !a.active || !a.license_id;
    if (a.active && a.license_id) {
      liberarBtn.addEventListener('click', () => resetActivation(a, liberarBtn));
    }
    actions.append(liberarBtn);
    tr.append(actions);

    fragmento.append(tr);
  }
  el.activeBody.append(fragmento);
}

function renderRecent() {
  const ativacoes = state.activations
    .slice()
    .sort((a, b) => String(b.last_seen_utc ?? '').localeCompare(String(a.last_seen_utc ?? '')))
    .slice(0, 10);

  if (!ativacoes.length) {
    emptyRow(el.recentBody, 5, 'Nenhuma abertura registrada.');
    return;
  }

  el.recentBody.replaceChildren();
  const fragmento = document.createDocumentFragment();
  for (const a of ativacoes) {
    const tr = document.createElement('tr');
    const nome = document.createElement('td');
    nome.textContent = a.holder_name ?? '—';
    tr.append(nome);

    const maquina = document.createElement('td');
    maquina.className = 'mono';
    maquina.textContent = a.machine_id ?? '—';
    tr.append(maquina);

    const quando = document.createElement('td');
    quando.textContent = formatDate(a.last_seen_utc);
    tr.append(quando);

    const aberturas = document.createElement('td');
    aberturas.textContent = String(a.usage_count);
    tr.append(aberturas);

    const situacao = document.createElement('td');
    situacao.append(badge(activationSituation(a)));
    tr.append(situacao);

    fragmento.append(tr);
  }
  el.recentBody.append(fragmento);
}

// A busca não altera os indicadores: só as tabelas precisam ser redesenhadas.
function renderFiltered() {
  renderKeys();
  renderActivations();
  renderRecent();
}

function renderAll() {
  renderSummary();
  renderFiltered();
}

// Exportação feita só no navegador: sai exatamente o que está filtrado na tela.
function csvCell(value) {
  let text = value === null || value === undefined ? '' : String(value);
  if (/^[=+\-@\t\r]/.test(text)) text = `'${text}`; // evita fórmula no Excel
  return `"${text.replace(/"/g, '""')}"`;
}

function downloadCsv(filename, header, rows) {
  const content = [header, ...rows].map((row) => row.map(csvCell).join(';')).join('\r\n');
  const url = URL.createObjectURL(new Blob([`\uFEFF${content}`], { type: 'text/csv;charset=utf-8' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 0);
}

function fileStamp() {
  return new Date().toISOString().slice(0, 10);
}

function exportKeys() {
  const rows = filteredKeys().map((row) => [
    pick(row, ['name', 'holderName', 'holder_name', 'cliente', 'customer']),
    pick(row, ['key_hash_prefix', 'keyHashPrefix', 'hash']),
    pick(row, ['machineId', 'machine_id', 'maquina', 'máquina']),
    formatDate(pick(row, ['issuedAt', 'issued_at', 'emitidaEm'])),
    formatValidity(row),
    pick(row, ['usage_count', 'usageCount', 'aberturas', 'activationsCount']) ?? 0,
    situationOf(row),
  ]);
  downloadCsv(`purgex-chaves-${fileStamp()}.csv`,
    ['Cliente', 'Chave', 'Máquina', 'Emitida em', 'Validade', 'Aberturas', 'Situação'], rows);
}

function exportActive() {
  const rows = filteredActivations()
    .slice()
    .sort((a, b) => String(b.last_seen_utc ?? '').localeCompare(String(a.last_seen_utc ?? '')))
    .map((a) => [
      a.holder_name, a.machine_id, formatDate(a.first_seen_utc),
      formatDate(a.last_seen_utc), a.usage_count, activationSituation(a),
    ]);
  downloadCsv(`purgex-ativos-${fileStamp()}.csv`,
    ['Cliente', 'Máquina', 'Primeira ativação', 'Última abertura', 'Aberturas', 'Situação'], rows);
}

function exportRecent() {
  const rows = state.activations
    .slice()
    .sort((a, b) => String(b.last_seen_utc ?? '').localeCompare(String(a.last_seen_utc ?? '')))
    .slice(0, 10)
    .map((a) => [
      a.holder_name, a.machine_id, formatDate(a.last_seen_utc), a.usage_count, activationSituation(a),
    ]);
  downloadCsv(`purgex-aberturas-${fileStamp()}.csv`,
    ['Cliente', 'Máquina', 'Quando', 'Aberturas', 'Situação'], rows);
}

let carregando = false;

async function loadKeys(notice = '') {
  if (carregando) return;
  carregando = true;
  const primeiroCarregamento = !state.rows.length;
  el.refreshBtn.disabled = true;
  el.refreshTopBtn.disabled = true;
  el.dashboard.dataset.skeleton = 'true';
  if (primeiroCarregamento) {
    skeletonRows(el.keysBody, 8);
    skeletonRows(el.activeBody, 7);
    skeletonRows(el.recentBody, 5);
  }
  setStatus(el.listStatus, 'Carregando dados...');
  setMascotState('working');
  try {
    const data = await invoke('painel-dados');
    state.rows = normalizeRows(data);
    state.activations = flattenActivations(state.rows);
    renderAll();
    setMascotState('done');
    setStatus(
      el.listStatus,
      notice || (state.rows.length ? '' : 'Nenhuma chave emitida ainda.'),
      notice ? 'ok' : '',
    );
    setStatus(
      el.activeStatus,
      state.activations.length ? '' : 'Nenhuma ativação registrada ainda.',
    );
  } catch (error) {
    handleError(error, el.listStatus, 'Não foi possível carregar os dados.');
    if (primeiroCarregamento) renderAll();
  } finally {
    carregando = false;
    el.refreshBtn.disabled = false;
    el.refreshTopBtn.disabled = false;
    delete el.dashboard.dataset.skeleton;
  }
}

async function regenerateKey(row, button) {
  const name = (row?.holder_name ?? '').trim();
  const machineId = (row?.machine_id ?? '').trim();
  if (!name || !machineId) {
    setStatus(el.listStatus, 'Não foi possível regenerar: nome ou ID da máquina ausente.', 'error');
    return;
  }

  const expRaw = row?.expires_utc;
  let days = 0;
  if (expRaw) {
    const diff = Math.ceil((new Date(expRaw).getTime() - Date.now()) / 86400000);
    days = diff > 0 ? diff : 30;
  }

  const prazo = days === 0 ? 'perpétua' : `${days} dia(s)`;
  const ok = window.confirm(`Gerar nova chave para ${name} (${machineId})?\n\nPrazo: ${prazo}.\nA chave antiga continua válida até você revogar.`);
  if (!ok) return;

  const original = button.textContent;
  button.disabled = true;
  button.textContent = 'GERANDO...';
  setStatus(el.listStatus, 'Gerando nova chave...');
  setMascotState('working');

  try {
    const body = { name, machineId, days };
    if (row?.note) body.note = String(row.note);
    const data = await invoke('emitir-chave', body);
    const code = extractCode(data);
    if (!code) throw new Error('A chave foi gerada, mas o código não veio na resposta.');
    setMascotState('done');

    el.generatedKey.value = code;
    setStatus(el.issueStatus, `Nova chave gerada para ${name}. Copie abaixo e envie ao cliente.`, 'ok');
    setStatus(el.listStatus, 'Nova chave gerada. Copie o código no card “Emitir chave”.', 'ok');
    document.querySelector('[data-view-target="issue"]')?.click();
    setTimeout(() => el.generatedKey.scrollIntoView({ behavior: 'smooth', block: 'center' }), 150);

    const revogarAntiga = !row?.revoked_at && row?.id
      ? window.confirm('Deseja revogar a chave antiga agora? (recomendado para evitar duas chaves válidas)')
      : false;
    if (revogarAntiga) {
      try {
        await revoke({ licenseId: row.id }, button, row);
        setStatus(el.issueStatus, `Nova chave gerada para ${name}. A chave antiga foi revogada. Copie a nova chave abaixo.`, 'ok');
      } catch {
        setStatus(el.listStatus, 'Nova chave gerada, mas não foi possível revogar a antiga. Revogue manualmente se quiser.', 'error');
      }
    }

    await loadKeys();
  } catch (error) {
    handleError(error, el.listStatus, 'Não foi possível regenerar a chave.');
  } finally {
    button.disabled = false;
    button.textContent = original;
  }
}

async function revoke(ids, button, row) {
  const body = { action: 'revoke' };
  if (ids.licenseId) body.licenseId = ids.licenseId;
  if (ids.keyHash) body.keyHash = ids.keyHash;

  // UI otimista: a linha muda na hora; em caso de erro o valor volta.
  const anterior = row ? { status: row.status, revokedAt: row.revokedAt } : null;
  if (row) {
    row.status = 'revoked';
    cacheLinhas.delete(row);
    renderKeys();
  }
  button.disabled = true;
  setStatus(el.listStatus, 'Revogando chave...');
  setMascotState('working');
  try {
    await invoke('administrar', body);
    setMascotState('done');
    await loadKeys('Chave revogada.');
  } catch (error) {
    if (anterior) {
      if (anterior.status === undefined) delete row.status;
      else row.status = anterior.status;
      if (anterior.revokedAt === undefined) delete row.revokedAt;
      else row.revokedAt = anterior.revokedAt;
      cacheLinhas.delete(row);
      renderAll();
    }
    handleError(error, el.listStatus, 'Não foi possível revogar a chave.');
    button.disabled = false;
  }
}

async function resetActivation(a, button) {
  const anterior = a.active;
  // UI otimista: só o badge e o botão desta linha mudam, sem redesenhar a tabela.
  a.active = false;
  button.disabled = true;
  const badgeCell = button.closest('tr')?.children[5];
  if (badgeCell) badgeCell.replaceChildren(badge(activationSituation(a)));
  setStatus(el.activeStatus, 'Liberando ativação...');
  setMascotState('working');
  try {
    await invoke('administrar', {
      action: 'reset_activation',
      licenseId: a.license_id,
      machineId: a.machine_id,
    });
    setMascotState('done');
    await loadKeys('Ativação liberada. A máquina precisará validar novamente.');
  } catch (error) {
    a.active = anterior;
    renderAll();
    handleError(error, el.activeStatus, 'Não foi possível liberar a ativação.');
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
    if (data?.session) await applySession(data.session);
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
  setMascotState('working');
  try {
    const data = await invoke('emitir-chave', body);
    const code = extractCode(data);
    if (!code) throw new Error('A chave foi emitida, mas o código não veio na resposta.');
    setMascotState('done');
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

function clearData() {
  state.rows = [];
  state.activations = [];
  el.generatedKey.value = '';
  emptyRow(el.keysBody, 8, 'Nenhuma chave carregada.');
  emptyRow(el.activeBody, 7, 'Nenhuma ativação carregada.');
  emptyRow(el.recentBody, 5, 'Nenhuma abertura carregada.');
  el.statKeys.textContent = '—';
  el.statActive.textContent = '—';
  el.statMachines.textContent = '—';
  el.statOpens.textContent = '—';
  el.statLast.textContent = '—';
  el.rateValue.textContent = '—';
  el.rateFill.style.width = '0%';
  el.activityCount.textContent = '—';
  el.activityBars.replaceChildren();
  el.idleCount.textContent = '—';
  el.idleList.replaceChildren();
  el.expiringCount.textContent = '—';
  el.expiringList.replaceChildren();
  setStatus(el.topbarStatus, '');
  state.situation = '';
  document.querySelectorAll('[data-situation]').forEach((button) => {
    button.setAttribute('aria-pressed', String(button.dataset.situation === ''));
  });
}

async function applySession(session) {
  if (aplicandoSessao) return;
  aplicandoSessao = true;
  try {
    if (!session) {
      closeMfaPanel();
      showView(null);
      ultimaCarga = false;
      clearData();
      setMascotState('idle');
      return;
    }
    if (await maybeRequireMfa(session)) {
      el.dashboard.hidden = true;
      el.loginCard.hidden = false;
      return;
    }
    revealDashboard(session);
  } finally {
    aplicandoSessao = false;
  }
}

async function signOut() {
  try {
    const { error } = await supabase.auth.signOut();
    if (error) throw error;
  } catch (error) {
    handleError(error, el.topbarStatus, 'Não foi possível sair.');
  }
}

async function init() {
  setMascotState('idle');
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

  try {
    const sdk = await import('https://esm.sh/@supabase/supabase-js@2');
    createClient = sdk.createClient;
  } catch (erro) {
    const aviso = 'Não foi possível carregar a biblioteca de acesso. Recarregue a página.';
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
  el.mfaForm.addEventListener('submit', submitMfa);
  el.mfaEnrollBtn.addEventListener('click', enrollMfa);
  el.mfaCancelBtn.addEventListener('click', signOut);
  el.mfaManageBtn.addEventListener('click', manageMfa);
  el.magicLinkBtn.addEventListener('click', sendMagicLink);
  el.copyKeyBtn.addEventListener('click', copyKey);
  el.refreshBtn.addEventListener('click', () => loadKeys());
  el.exportKeysBtn.addEventListener('click', exportKeys);
  el.exportActiveBtn.addEventListener('click', exportActive);
  el.exportRecentBtn.addEventListener('click', exportRecent);
  el.refreshTopBtn.addEventListener('click', () => loadKeys());
  el.filterInput.addEventListener('input', debounce(renderFiltered));
  document.querySelectorAll('[data-situation]').forEach((button) => {
    button.addEventListener('click', () => {
      state.situation = button.dataset.situation || '';
      document.querySelectorAll('[data-situation]').forEach((other) => {
        other.setAttribute('aria-pressed', String(other === button));
      });
      renderKeys();
    });
  });

  function toggleSort(header) {
    const table = header.dataset.table;
    const cfg = state.sort[table];
    if (!cfg) return;
    if (cfg.key === header.dataset.sort) cfg.dir = -cfg.dir;
    else { cfg.key = header.dataset.sort; cfg.dir = 1; }
    document.querySelectorAll(`th[data-sort][data-table="${table}"]`).forEach((other) => {
      const escolhido = other === header;
      other.setAttribute('aria-sort', escolhido ? (cfg.dir === 1 ? 'ascending' : 'descending') : 'none');
    });
    renderAll();
  }
  document.querySelectorAll('th[data-sort]').forEach((header) => {
    header.addEventListener('click', () => toggleSort(header));
    header.addEventListener('keydown', (event) => {
      if (event.key === 'Enter' || event.key === ' ') {
        event.preventDefault();
        toggleSort(header);
      }
    });
  });

  document.querySelectorAll('[data-period]').forEach((button) => {
    button.addEventListener('click', () => {
      const periodo = Number(button.dataset.period);
      state.period = Number.isFinite(periodo) ? periodo : 30;
      document.querySelectorAll('[data-period]').forEach((other) => {
        other.setAttribute('aria-pressed', String(other === button));
      });
      renderSummary();
    });
  });
  el.logoutBtn.addEventListener('click', signOut);

  supabase.auth.onAuthStateChange((_event, session) => {
    applySession(session);
  });

  const { data } = await supabase.auth.getSession();
  applySession(data?.session ?? null);
}

init();
