// The native details element remains usable without JavaScript. With JavaScript
// it becomes a modal, while the original form controls stay in the same form.
window.initJobFilterLayout = () => {
  const filters = document.getElementById('job-filters');
  if (!filters || filters.dataset.modalReady) return;
  filters.dataset.modalReady = 'true';
  const form = filters.closest('form');
  const summary = filters.querySelector(':scope > summary');
  const panel = filters.querySelector('.jb-filter-content');
  const closeButton = filters.querySelector('.jb-filter-dismiss');
  const backdrop = filters.querySelector('.jb-filter-backdrop');
  const resultSort = document.querySelector('[data-job-sort]');
  const formSort = document.getElementById('Sort');
  let previousOverflow = '';
  let locked = false;

  filters.classList.add('jb-filters-enhanced');
  form.classList.add('js-job-toolbar');
  panel.setAttribute('role', 'dialog');
  panel.setAttribute('aria-modal', 'true');
  panel.setAttribute('aria-labelledby', 'jb-filter-title');
  closeButton.hidden = false;

  function close(restoreFocus = true) {
    filters.open = false;
    if (locked) {
      document.documentElement.style.overflow = previousOverflow;
      locked = false;
    }
    form.classList.remove('is-modal-open');
    if (restoreFocus && filters.isConnected) summary.focus();
  }
  window.closeJobFilterModal = close;
  filters.addEventListener('toggle', () => {
    if (filters.open) {
      if (!locked) {
        previousOverflow = document.documentElement.style.overflow;
        document.documentElement.style.overflow = 'hidden';
        locked = true;
      }
      form.classList.add('is-modal-open');
      closeButton.focus();
    } else if (locked) {
      close(false);
    }
  });
  form.addEventListener('invalid', event => {
    if (filters.contains(event.target) && !filters.open) {
      filters.open = true;
      window.setTimeout(() => event.target.focus(), 0);
    }
  }, true);
  closeButton.addEventListener('click', () => close());
  backdrop.addEventListener('click', () => close());
  filters.addEventListener('keydown', event => {
    if (!filters.open) return;
    if (event.key === 'Escape') {
      const nested = event.target.closest('details');
      if (nested && nested !== filters && nested.open) {
        nested.open = false;
        nested.querySelector('summary')?.focus();
      } else close();
      event.preventDefault();
      event.stopPropagation();
      return;
    }
    if (event.key !== 'Tab') return;
    const focusable = Array.from(panel.querySelectorAll('summary, a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled])'))
      .filter(element => element.tabIndex >= 0 && element.getClientRects().length && !element.closest('[hidden]'));
    if (!focusable.length) return;
    const first = focusable[0], last = focusable[focusable.length - 1];
    if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
    else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
  });

  if (resultSort && formSort) {
    const label = resultSort.closest('.jb-listing-sort');
    label.hidden = false;
    document.querySelector('.jb-sort-current')?.setAttribute('hidden', '');
    resultSort.addEventListener('change', () => {
      formSort.value = resultSort.value;
      formSort.dispatchEvent(new Event('change', { bubbles: true }));
      form.requestSubmit();
    });
  }
};
window.initJobFilterLayout();
