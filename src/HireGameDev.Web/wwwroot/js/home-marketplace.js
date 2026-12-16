(() => {
  const drawer = document.getElementById('hgd-mobile-drawer');
  const toggle = document.querySelector('[data-mobile-menu-toggle]');
  if (!drawer || !toggle) return;
  drawer.addEventListener('click', event => {
    if (!event.target.closest('a[href^="#"]')) return;
    drawer.classList.remove('is-open');
    toggle.setAttribute('aria-expanded', 'false');
  });
})();
