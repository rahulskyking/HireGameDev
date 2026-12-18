(() => {
  const button = document.querySelector('[data-studio-sidebar-toggle]');
  const layout = document.querySelector('.has-studio-shell .workspace-layout');
  if (!button || !layout) return;
  button.addEventListener('click', () => {
    const collapsed = layout.classList.toggle('studio-sidebar-collapsed');
    button.setAttribute('aria-expanded', String(!collapsed));
    button.setAttribute('aria-label', collapsed ? 'Expand studio sidebar' : 'Collapse studio sidebar');
    button.textContent = collapsed ? '›' : '‹';
  });
})();
