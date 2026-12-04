(() => {
  let busy = false;
  const status = document.createElement('div');
  status.className = 'jb-search-status';
  status.setAttribute('role', 'status');
  status.setAttribute('aria-live', 'polite');
  document.querySelector('.jb').before(status);

  function showError(message) {
    status.textContent = message;
    const panel = document.querySelector('.jb-filters[open] .jb-filter-actions');
    if (panel && matchMedia('(max-width: 760px)').matches) {
      let error = document.querySelector('.jb-filter-error');
      if (!error) { error = document.createElement('p'); error.className = 'jb-filter-error jb-alert'; panel.before(error); }
      error.textContent = message;
    }
  }

  async function load(url, options = {}, historyMode = 'push') {
    if (busy) return;
    busy = true;
    let page = document.querySelector('.jb');
    page.setAttribute('aria-busy', 'true');
    document.querySelector('.jb-filter-error')?.remove();
    status.textContent = 'Loading jobs…';
    try {
      const response = await fetch(url, { ...options, credentials: 'same-origin', headers: { 'X-Requested-With': 'XMLHttpRequest' } });
      const responseUrl = new URL(response.url, location.href);
      if (responseUrl.origin !== location.origin) { location.assign(response.url); return; }
      const html = await response.text();
      const parsed = new DOMParser().parseFromString(html, 'text/html');
      const next = parsed.querySelector('.jb');
      if (!next) {
        if (response.ok && (options.method || 'GET') === 'GET') { location.assign(response.url); return; }
        showError(response.status === 429
          ? 'Search limit reached. Please try again later.'
          : 'Unable to load jobs. Please try again.');
        return;
      }
      page.replaceWith(next);
      page = next;
      window.initJobSkillsFilter();
      window.initJobFilterSelects();
      window.initJobFilterLayout();
      if (historyMode === 'push') history.pushState(null, '', responseUrl.pathname + responseUrl.search + responseUrl.hash);
      const heading = page.querySelector('#job-results-heading');
      status.textContent = heading ? `Results updated. ${heading.textContent.trim()}.` : 'Results updated.';
      if (heading) { heading.tabIndex = -1; heading.focus({ preventScroll: true }); }
    } catch {
      showError('Could not load jobs. Check your connection and try again.');
    } finally {
      page.removeAttribute('aria-busy');
      busy = false;
    }
  }

  document.addEventListener('submit', event => {
    const form = event.target;
    if (!form.matches('.jb-filter-form')) return;
    event.preventDefault();
    if (busy) return;
    const method = form.method.toUpperCase();
    const data = new FormData(form);
    if (method === 'POST') {
      load(form.action, { method: 'POST', body: data });
    } else {
      const url = new URL(form.action, location.href);
      url.search = new URLSearchParams(data).toString();
      load(url.href);
    }
  });

  document.addEventListener('click', event => {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    const link = event.target.closest('.jb-quick-filters a, .jb-active-filters a, .jb-pagination a, .jb-clear, .jb-empty a, .jb-filters .jb-note a');
    if (!link || link.target || link.hasAttribute('download')) return;
    const url = new URL(link.href, location.href);
    if (url.origin !== location.origin || !/^\/jobs\/?$/i.test(url.pathname)) return;
    event.preventDefault();
    load(url.href);
  });

  window.addEventListener('popstate', () => {
    if (busy) { location.reload(); return; }
    load(location.href, {}, 'none');
  });
})();
