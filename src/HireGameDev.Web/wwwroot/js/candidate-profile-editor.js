(() => {
  const form = document.querySelector('[data-profile-step-form]');
  if (!form) return;
  const bio = form.querySelector('[data-bio-counter-input]');
  const bioCount = form.querySelector('[data-bio-count]');
  if (bio && bioCount) {
    const updateBioCount = () => { bioCount.textContent = `${bio.value.length} / 1,500`; };
    bio.addEventListener('input', updateBioCount);
    updateBioCount();
  }
  // Keep the active step visible without scrolling the page on narrow screens.
  const stepper = document.querySelector('.candidate-onboarding .c-stepper');
  const currentStep = stepper?.querySelector('[aria-current="step"]');
  if (stepper && currentStep && stepper.scrollWidth > stepper.clientWidth) {
    stepper.scrollLeft = currentStep.offsetLeft - stepper.offsetLeft;
  }
  const errors = form.querySelector('.validation-summary-errors');
  if (errors) { errors.tabIndex = -1; errors.focus(); }
  let navigating = false;
  // Compare submitted values, including repeated rows, rather than search fields used only for filtering.
  const snapshot = () => Array.from(new FormData(form).entries()).map(([key, value]) => {
    if (value instanceof File) return [key, value.name, value.size, value.lastModified];
    return [key, value];
  });
  const initial = JSON.stringify(snapshot());
  const hasChanges = () => JSON.stringify(snapshot()) !== initial;
  const status = document.createElement('p');
  status.className = 'candidate-editor-status';
  status.setAttribute('role', 'status');
  status.textContent = 'Changes not saved yet';
  status.hidden = true;
  form.prepend(status);
  const update = () => { status.hidden = !hasChanges(); };
  form.addEventListener('input', update);
  form.addEventListener('change', update);
  form.addEventListener('click', event => {
    if (event.target.closest('[data-repeat-add], [data-repeat-remove], [data-skill-remove], [data-skill-add-row]')) {
      setTimeout(update, 0);
    }
  });
  form.addEventListener('submit', event => {
    navigating = true;
    queueMicrotask(() => { if (event.defaultPrevented) navigating = false; });
  });
  document.addEventListener('click', event => {
    if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
    const link = event.target.closest('a[href]');
    if (!link || link.target || link.hasAttribute('download')) return;
    const url = new URL(link.href, location.href);
    if (url.origin === location.origin && url.pathname === location.pathname && url.search === location.search) return;
    if (hasChanges() && !window.confirm('You have unsaved changes. Leave without saving?')) { event.preventDefault(); return; }
    if (hasChanges()) navigating = true;
  });
  window.addEventListener('beforeunload', event => {
    if (!navigating && hasChanges()) { event.preventDefault(); event.returnValue = ''; }
  });
  window.addEventListener('pageshow', () => { navigating = false; update(); });
})();
