// PURGEX — loja pública. Toda chamada passa pelo Worker (/v1/loja).
// Nenhuma chave, segredo ou URL do Supabase aparece neste arquivo.

const ENDPOINT = '/v1/loja';
const money = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

const planCard = document.getElementById('planCard');
const planList = document.getElementById('planList');
const formCard = document.getElementById('formCard');
const form = document.getElementById('checkoutForm');
const formStatus = document.getElementById('formStatus');
const payBtn = document.getElementById('payBtn');
const pixCard = document.getElementById('pixCard');
const qrImg = document.getElementById('qrImg');
const pixText = document.getElementById('pixText');
const pixStatus = document.getElementById('pixStatus');
const copyTrackBtn = document.getElementById('copyTrackBtn');
const tokenReveal = document.getElementById('tokenReveal');
const licenseCodeText = document.getElementById('licenseCodeText');
const copyLicenseBtn = document.getElementById('copyLicenseBtn');

let requestId = null;
let requestMachineId = null;
let reference = null;
let pollTimer = null;
let tokenShown = false;

// Link de acompanhamento: /loja/?ref=<uuid> reabre o status sem depender da sessão.
const trackingRef = (() => {
  const raw = new URLSearchParams(window.location.search).get('ref') || '';
  return /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(raw)
    ? raw.toLowerCase()
    : '';
})();

function trackingUrl() {
  return `${window.location.origin}${window.location.pathname}?ref=${encodeURIComponent(reference)}`;
}

function syncTrackingUrl() {
  if (!reference) return;
  window.history.replaceState(null, '', trackingUrl());
  copyTrackBtn.hidden = false;
}

function accessTokenKey(ref) {
  return `purgex-access-token-${ref}`;
}

function saveAccessToken(ref, token) {
  if (!ref || !token) return;
  try { sessionStorage.setItem(accessTokenKey(ref), token); } catch {}
}

function loadAccessToken(ref) {
  if (!ref) return '';
  try { return sessionStorage.getItem(accessTokenKey(ref)) || ''; } catch { return ''; }
}

async function revealLicense() {
  if (tokenShown || !reference) return;
  const accessToken = loadAccessToken(reference);
  if (!accessToken) return;
  try {
    const data = await call({ action: 'revelar', reference, accessToken });
    if (data && data.ok && typeof data.code === 'string' && data.code) {
      licenseCodeText.value = data.code;
      tokenReveal.hidden = false;
      tokenShown = true;
    }
  } catch {
    // Se não conseguir revelar agora, mantém o e-mail como backup e tenta no próximo poll.
  }
}

function openTracking() {
  reference = trackingRef;
  syncTrackingUrl();
  planCard.hidden = true;
  formCard.hidden = true;
  pixCard.hidden = false;
  qrImg.hidden = true;
  pixText.closest('label').hidden = true;
  setStatus(pixStatus, 'Acompanhando pedido…');
  watchOrder();
}

async function copyTrackingLink() {
  if (!reference) return;
  const link = trackingUrl();
  try {
    await navigator.clipboard.writeText(link);
    setStatus(pixStatus, 'Link de acompanhamento copiado.');
  } catch {
    setStatus(pixStatus, `Copie este link: ${link}`);
  }
}

// Turnstile é opt-in: sem chave em config.js, nada é carregado e a loja segue
// exatamente como antes. O segredo fica somente no Worker.
const turnstileSiteKey = String(window.PURGEX_TURNSTILE_SITE_KEY || '').trim();
let turnstileWidgetId = null;
let plansReady = false;
let turnstileReady = !turnstileSiteKey;
let submitting = false;

function updatePayButton() {
  payBtn.disabled = submitting || !plansReady || !turnstileReady;
}

function setupTurnstile() {
  if (!turnstileSiteKey) return;
  const slot = document.getElementById('turnstileSlot');
  slot.hidden = false;
  const widget = document.createElement('div');
  widget.className = 'cf-turnstile';
  const script = document.createElement('script');
  script.src = 'https://challenges.cloudflare.com/turnstile/v0/api.js?render=explicit';
  script.async = true;
  script.defer = true;
  const falhaVerificacao = () => {
    setStatus(formStatus, 'Não foi possível carregar a verificação de segurança. Recarregue a página.', 'error');
  };
  script.onload = () => {
    if (!window.turnstile) { falhaVerificacao(); return; }
    turnstileWidgetId = window.turnstile.render(widget, {
      sitekey: turnstileSiteKey,
      theme: 'dark',
      callback: () => { turnstileReady = true; updatePayButton(); },
      'expired-callback': () => { turnstileReady = false; updatePayButton(); },
      'error-callback': () => { turnstileReady = false; updatePayButton(); },
    });
  };
  script.onerror = falhaVerificacao;
  slot.appendChild(widget);
  document.head.appendChild(script);
}

function resetTurnstile() {
  turnstileReady = false;
  if (turnstileWidgetId !== null && window.turnstile) window.turnstile.reset(turnstileWidgetId);
  updatePayButton();
}

function turnstileToken() {
  if (!turnstileSiteKey || turnstileWidgetId === null || !window.turnstile) return '';
  return String(window.turnstile.getResponse(turnstileWidgetId) || '');
}

const reasons = {
  invalid_request: 'Confira os dados informados.',
  invalid_customer: 'Nome, CPF/CNPJ, e-mail ou ID da máquina inválidos.',
  invalid_plan: 'Escolha um dos planos disponíveis.',
  rate_limited: 'Muitas tentativas em pouco tempo. Aguarde um minuto.',
  challenge_failed: 'Confirme o desafio de segurança novamente.',
  payment_unavailable: 'A cobrança não pôde ser criada agora. Tente novamente em instantes.',
  not_found: 'Pedido não encontrado. Confira o link ou gere uma nova cobrança.',
  service_unavailable: 'A loja está temporariamente indisponível.',
  upstream_error: 'A loja está temporariamente indisponível.',
  server_misconfigured: 'A loja ainda não foi configurada pelo vendedor.',
};

function setStatus(element, text, kind = '') {
  element.textContent = text;
  element.className = `status${kind ? ` ${kind}` : ''}`;
}

function describe(error) {
  return reasons[error.reason] || 'Não foi possível concluir. Tente novamente.';
}

async function call(body) {
  let response;
  try {
    response = await fetch(ENDPOINT, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify(body),
    });
  } catch {
    throw { reason: 'service_unavailable' };
  }
  let data;
  try {
    data = await response.json();
  } catch {
    throw { reason: 'upstream_error' };
  }
  if (!response.ok || !data || data.ok !== true) throw data || { reason: 'upstream_error' };
  return data;
}

function skeletonPlans() {
  planList.replaceChildren();
  const caixa = document.createElement('div');
  caixa.className = 'plan-skeleton';
  caixa.setAttribute('role', 'status');
  caixa.setAttribute('aria-label', 'Carregando planos…');
  for (const largura of [78, 64, 72]) {
    const linha = document.createElement('span');
    linha.className = 'skel-line';
    linha.style.setProperty('--skel-largura', `${largura}%`);
    caixa.append(linha);
  }
  planList.append(caixa);
}

async function loadPlans() {
  skeletonPlans();
  try {
    const data = await call({ action: 'planos' });
    planList.replaceChildren();
    data.plans.forEach((plan, index) => {
    const label = document.createElement('label');
    label.className = 'plan';
    const radio = document.createElement('input');
    radio.type = 'radio';
    radio.name = 'plan';
    radio.value = plan.code;
    if (index === 1) radio.checked = true;
    const days = document.createElement('strong');
    days.className = 'plan-days';
    days.textContent = `${plan.days} dias`;
    const price = document.createElement('span');
    price.className = 'plan-price';
    price.textContent = money.format(plan.priceCents / 100);
    const per = document.createElement('small');
    per.className = 'plan-per';
    per.textContent = 'por licen?a';
    label.append(radio, days, price, per);
    planList.appendChild(label);
  });
    plansReady = true;
    updatePayButton();
  } catch (error) {
    // O erro é da lista de planos: mostrar aqui, senão o cartão 1 fica preso em "Carregando…".
    const message = document.createElement('p');
    message.className = 'muted retry-hint';
    message.textContent = `${describe(error)} Clique para tentar novamente.`;
    message.addEventListener('click', () => {
      skeletonPlans();
      loadPlans();
    });
    planList.replaceChildren(message);
    plansReady = false;
    updatePayButton();
  }
}

const statusText = {
  WAITING: 'Aguardando pagamento…',
  PAID: 'Pagamento confirmado. Emitindo a chave…',
  ISSUED: 'Chave emitida. Enviando por e-mail…',
  EMAIL_SENT: 'Pronto! A chave foi enviada para o e-mail informado.',
  EMAIL_FAILED: 'A chave foi emitida, mas o e-mail falhou. Entre em contato com o vendedor.',
  REVIEW: 'Pagamento em conferência. Aguarde contato.',
  DECLINED: 'Pagamento recusado pelo PagBank.',
  CANCELED: 'A cobrança expirou. Gere outra se ainda quiser a licença.',
};

function watchOrder() {
  let attempts = 0;
  let falhas = 0;
  if (pollTimer) clearInterval(pollTimer);
  const check = async () => {
    attempts += 1;
    if (attempts > 150) {
      clearInterval(pollTimer);
      setStatus(pixStatus, 'Esta página parou de acompanhar o pedido. O e-mail ainda será enviado após o pagamento.');
      return;
    }
    try {
      const data = await call({ action: 'status', reference });
      // Num link de acompanhamento o QR não veio do formulário: preenche aqui.
      if (data.qrText) pixText.value = data.qrText;
      if (data.qrPngUrl) {
        if (qrImg.src !== data.qrPngUrl) qrImg.src = data.qrPngUrl;
        qrImg.hidden = false;
      }
      if (data.qrText || data.qrPngUrl) pixText.closest('label').hidden = false;
      const done = ['EMAIL_SENT', 'EMAIL_FAILED', 'REVIEW', 'DECLINED', 'CANCELED'].includes(data.status);
      const kind = data.status === 'EMAIL_SENT' ? 'ok'
        : ['EMAIL_FAILED', 'DECLINED', 'CANCELED'].includes(data.status) ? 'error' : '';
      setStatus(pixStatus, statusText[data.status] || 'Atualizando…', kind);
      if (['ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED'].includes(data.status)) {
        await revealLicense();
      }
      falhas = 0;
      if (done) clearInterval(pollTimer);
    } catch (error) {
      if (error?.reason === 'not_found') {
        clearInterval(pollTimer);
        setStatus(pixStatus, describe(error), 'error');
        return;
      }
      // Falha de rede não muda o estado: avisa depois de algumas tentativas e segue tentando.
      falhas += 1;
      if (falhas >= 3) {
        setStatus(pixStatus, 'Sem conexão. Tentando novamente…');
      }
    }
  };
  // Intervalo primeiro: se a checagem imediata encerrar, não recria o timer.
  pollTimer = setInterval(() => { void check(); }, 8000);
  void check();
}

form.addEventListener('submit', async (event) => {
  event.preventDefault();
  const plan = document.querySelector('input[name="plan"]:checked')?.value;
  if (!plan) {
    setStatus(formStatus, 'Escolha um dos prazos acima.', 'error');
    return;
  }

  if (turnstileSiteKey && !turnstileToken()) {
    setStatus(formStatus, 'Confirme o desafio de segurança antes de continuar.', 'error');
    return;
  }
  submitting = true;
  updatePayButton();
  setStatus(formStatus, 'Gerando cobrança…');
  const machineId = document.getElementById('machineInput').value.trim();
  // O requestId só é reaproveitado para a MESMA máquina: trocar o ID não pode
  // recuperar uma cobrança emitida para outro computador.
  if (!requestId || requestMachineId !== machineId) {
    try {
      const savedId = sessionStorage.getItem('purgex-request-id');
      const savedMachine = sessionStorage.getItem('purgex-request-machine');
      if (savedId && savedMachine === machineId) {
        requestId = savedId;
      } else {
        requestId = crypto.randomUUID();
        sessionStorage.setItem('purgex-request-id', requestId);
        sessionStorage.setItem('purgex-request-machine', machineId);
      }
    } catch {
      requestId = crypto.randomUUID();
      setStatus(formStatus, 'Não foi possível guardar o código desta cobrança nesta aba; se recarregar, outra pode ser criada.', 'error');
    }
    requestMachineId = machineId;
  }

  try {
    const data = await call({
      action: 'criar',
      requestId,
      plan,
      name: document.getElementById('nameInput').value,
      taxId: document.getElementById('taxIdInput').value,
      email: document.getElementById('emailInput').value,
      machineId,
      turnstileToken: turnstileToken(),
    });

    reference = data.reference;
    if (typeof data.accessToken === 'string' && data.accessToken) {
      saveAccessToken(reference, data.accessToken);
    }
    syncTrackingUrl();
    qrImg.src = data.qrPngUrl || '';
    qrImg.hidden = !data.qrPngUrl;
    pixText.value = data.qrText || '';
    planCard.hidden = true;
    formCard.hidden = true;
    pixCard.hidden = false;
    setStatus(pixStatus, data.reused && data.status !== 'WAITING'
      ? (statusText[data.status] || 'Pedido anterior recuperado.')
      : 'Aguardando pagamento…');
    if (['ISSUED', 'EMAIL_SENT', 'EMAIL_FAILED'].includes(data.status)) {
      await revealLicense();
    }
    watchOrder();
  } catch (error) {
    setStatus(formStatus, describe(error), 'error');
    submitting = false;
    resetTurnstile();
    updatePayButton();
  }
});

document.getElementById('copyPixBtn').addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(pixText.value);
    setStatus(pixStatus, 'Código Pix copiado.');
  } catch {
    pixText.select();
    setStatus(pixStatus, 'Selecione e copie o código acima.');
  }
});

copyLicenseBtn.addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(licenseCodeText.value);
    setStatus(pixStatus, 'Chave copiada. Guarde-a em local seguro.', 'ok');
  } catch {
    licenseCodeText.select();
    setStatus(pixStatus, 'Selecione e copie a chave acima.', 'ok');
  }
});

copyTrackBtn.addEventListener('click', copyTrackingLink);
setupTurnstile();
if (trackingRef) openTracking();
loadPlans();
