// Open the existing editor before moving to the requested section.
(() => {
  const editor = document.getElementById('studio-profile-edit');
  if (!editor) return;
  document.addEventListener('click', event => {
    const link = event.target.closest('[data-studio-edit-target]');
    if (!link) return;
    const heading = document.getElementById(link.dataset.studioEditTarget);
    if (!heading) return;
    event.preventDefault();
    editor.open = true;
    heading.scrollIntoView({ block: 'start' });
    heading.setAttribute('tabindex', '-1');
    heading.focus({ preventScroll: true });
  });
})();
