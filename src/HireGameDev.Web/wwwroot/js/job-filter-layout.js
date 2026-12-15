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
  const cancelButton = filters.querySelector('.jb-filter-cancel');
  const backdrop = filters.querySelector('.jb-filter-backdrop');
  const resultSort = document.querySelector('[data-job-sort]');
  const formSort = document.getElementById('Sort');
  let previousOverflow = '';
  let locked = false;
  let savedFields = null;
  let invalidField = null;

  filters.classList.add('jb-filters-enhanced');
  form.classList.add('js-job-toolbar');
  panel.setAttribute('role', 'dialog');
  panel.setAttribute('aria-modal', 'true');
  panel.setAttribute('aria-labelledby', 'jb-filter-title');
  closeButton.hidden = false;
  if (cancelButton) cancelButton.hidden = false;

  function saveFields() {
    return Array.from(panel.querySelectorAll('select[name], input[name], textarea[name], select[data-filter-ui]')).map(control => ({
      control,
      value: control.value,
      checked: control.checked,
      selected: control.tagName === 'SELECT' ? Array.from(control.options, option => option.selected) : null
    }));
  }
  function restoreFields() {
    if (!savedFields) return;
    for (const item of savedFields) {
      if (item.selected) Array.from(item.control.options).forEach((option, index) => { option.selected = item.selected[index]; });
      else if (item.control.type === 'checkbox' || item.control.type === 'radio') item.control.checked = item.checked;
      else item.control.value = item.value;
    }
    // Refresh enhanced summaries and the skills picker without invoking the
    // work-mode change handler, which can clear a previously selected city.
    for (const item of savedFields) {
      if (item.control.tagName === 'SELECT' && item.control.id !== 'WorkMode')
        item.control.dispatchEvent(new Event('change', { bubbles: true }));
    }
    savedFields = null;
  }
  function close(restoreFocus = true, discardChanges = true) {
    if (discardChanges) restoreFields();
    else savedFields = null;
    filters.open = false;
    if (locked) {
      document.documentElement.style.overflow = previousOverflow;
      locked = false;
    }
    form.classList.remove('is-modal-open');
    if (restoreFocus && filters.isConnected) summary.focus();
  }
  // Async result replacement has already submitted these values; do not roll them back.
  window.closeJobFilterModal = restoreFocus => close(restoreFocus, false);
  filters.addEventListener('toggle', () => {
    if (filters.open) {
      if (!locked) {
        savedFields = saveFields();
        previousOverflow = document.documentElement.style.overflow;
        document.documentElement.style.overflow = 'hidden';
        locked = true;
      }
      form.classList.add('is-modal-open');
      (invalidField || closeButton).focus();
      invalidField = null;
    } else if (locked) {
      close(false);
    }
  });
  form.addEventListener('invalid', event => {
    if (filters.contains(event.target) && !filters.open) {
      invalidField = event.target;
      filters.open = true;
    }
  }, true);
  closeButton.addEventListener('click', () => close());
  cancelButton?.addEventListener('click', () => close());
  backdrop.addEventListener('click', () => close());
  // Keep dropdown menus inside the scrollable dialog, flipping them above a
  // control near the bottom rather than expanding the filter grid.
  const fields = panel.querySelector('.jb-filter-fields');
  function positionMenu(details) {
    if (!fields || !details.open) return;
    const menu = details.querySelector(':scope > .searchable-select-menu, :scope > .jb-skill-menu');
    const trigger = details.querySelector(':scope > summary');
    if (!menu || !trigger) return;
    const bounds = fields.getBoundingClientRect();
    const anchor = trigger.getBoundingClientRect();
    const below = Math.max(0, bounds.bottom - anchor.bottom - 8);
    const above = Math.max(0, anchor.top - bounds.top - 8);
    const openUp = below < 220 && above > below;
    details.classList.toggle('jb-menu-up', openUp);
    menu.style.setProperty('--jb-menu-max-height', `${Math.max(80, Math.min(260, openUp ? above : below))}px`);
  }
  panel.addEventListener('toggle', event => {
    if (event.target instanceof HTMLDetailsElement && event.target !== filters) positionMenu(event.target);
  }, true);
  fields?.addEventListener('scroll', () => {
    fields.querySelectorAll('details[open]').forEach(positionMenu);
  }, { passive: true });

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
