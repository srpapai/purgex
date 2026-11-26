// PURGEX — navegação interna do painel: uma seção por vez, sem tocar na lógica
// de autenticação, emissão ou leitura de dados de app.js.

const links = Array.from(document.querySelectorAll('[data-view-target]'));
const views = Array.from(document.querySelectorAll('[data-view]'));

function showView(target) {
  if (!views.some((view) => view.dataset.view === target)) return;

  for (const view of views) view.hidden = view.dataset.view !== target;

  for (const link of links) {
    if (link.dataset.viewTarget === target) link.setAttribute('aria-current', 'page');
    else link.removeAttribute('aria-current');
  }

  window.scrollTo({ top: 0, behavior: 'smooth' });
}

for (const link of links) {
  link.addEventListener('click', (event) => {
    event.preventDefault();
    showView(link.dataset.viewTarget);
  });
}

showView(links.find((link) => link.getAttribute('aria-current') === 'page')?.dataset.viewTarget || 'summary');
