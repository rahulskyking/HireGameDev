window.initJobFilterLayout = () => {
  const filters = document.getElementById('job-filters');
  if (!filters) return;
  filters.classList.add('jb-filters-enhanced');
  if (matchMedia('(max-width: 760px)').matches) filters.open = false;
  filters.addEventListener('keydown', event => {
    if (event.key === 'Tab' && filters.open && matchMedia('(max-width: 760px)').matches) {
      const focusable = Array.from(filters.querySelectorAll('summary, a[href], button:not([disabled]), input:not([disabled]), select:not([disabled])'))
        .filter(element => element.tabIndex >= 0 && element.getClientRects().length && !element.closest('details:not([open]) > :not(summary)'));
      if (focusable.length) {
        const first = focusable[0], last = focusable[focusable.length - 1];
        if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
        else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
      }
    }
    if (event.key === 'Escape' && filters.open && matchMedia('(max-width: 760px)').matches) {
      filters.open = false;
      filters.querySelector(':scope > summary').focus();
      event.stopPropagation();
    }
  });
};
window.initJobFilterLayout();

matchMedia('(max-width: 760px)').addEventListener('change', event => {
  const filters = document.getElementById('job-filters');
  if (filters) filters.open = !event.matches;
});
