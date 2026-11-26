// PURGEX — configuração pública da loja.
// A chave do site do Cloudflare Turnstile é pública e pode ficar aqui.
// O segredo do Turnstile NUNCA fica neste arquivo: vai como TURNSTILE_SECRET
// no Worker, configurado com `wrangler secret put TURNSTILE_SECRET`.
// Deixe vazio para manter a loja sem desafio, exatamente como antes.
window.PURGEX_TURNSTILE_SITE_KEY = '0x4AAAAAAGUp1Hj_GHXr-rDK';
