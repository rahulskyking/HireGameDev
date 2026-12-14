// The original select remains the form control; the menu is a progressive enhancement.
(() => {
  function enhance(select) {
    if (select.dataset.nativeSearch || select.hidden || select.closest('template') || Array.from(select.options).filter(o => o.value).length <= 5) return;
    select.dataset.nativeSearch = 'true';
    const label = select.labels?.[0] || select.closest('.c-field, .jw-field, .jb-field')?.querySelector('label');
    const name = select.getAttribute('aria-label') || label?.textContent.trim() || 'options';
    const wrapper = document.createElement('div'); wrapper.className = 'searchable-select';
    const details = document.createElement('details');
    const summary = document.createElement('summary'); summary.className = 'c-select';
    if (select.getAttribute('aria-describedby')) summary.setAttribute('aria-describedby', select.getAttribute('aria-describedby'));
    const menu = document.createElement('div'); menu.className = 'searchable-select-menu';
    const search = document.createElement('input'); search.type = 'search'; search.className = 'c-input'; search.autocomplete = 'off';
    search.placeholder = `Search ${name.toLowerCase()}`; search.setAttribute('aria-label', `Search ${name.toLowerCase()} options`);
    const list = document.createElement('div'); list.className = 'searchable-select-options';
    const empty = document.createElement('p'); empty.textContent = 'No matching options.'; empty.hidden = true;
    const error = document.createElement('span'); error.className = 'searchable-select-error'; error.hidden = true; error.setAttribute('role', 'alert');
    select.classList.add('searchable-select-native'); select.tabIndex = -1; select.setAttribute('aria-hidden', 'true');
    const updateSummary = () => {
      const chosen = Array.from(select.selectedOptions);
      const text = select.multiple ? (chosen.length ? `${chosen.length} selected` : 'Choose options') : (chosen[0]?.textContent.trim() || 'Choose an option');
      summary.textContent = text;
      summary.setAttribute('aria-label', `${name}: ${text}${select.required ? ', required' : ''}`);
      summary.setAttribute('aria-disabled', String(select.disabled));
      summary.tabIndex = select.disabled ? -1 : 0;
      if (select.disabled) details.open = false;
      if (select.validity.valid) { error.hidden = true; summary.removeAttribute('aria-invalid'); }
    };
    const render = () => {
      const term = search.value.trim().toLocaleLowerCase(); let count = 0;
      list.replaceChildren();
      for (const option of select.options) {
        if (option.hidden || !(option.textContent + ' ' + (option.dataset.searchKeywords || '')).toLocaleLowerCase().includes(term)) continue;
        const button = document.createElement('button'); button.type = 'button'; button.textContent = option.textContent;
        button.disabled = option.disabled || !!option.closest('optgroup:disabled');
        button.setAttribute('aria-pressed', String(option.selected));
        button.addEventListener('click', () => {
          if (select.multiple) option.selected = !option.selected;
          else option.selected = true;
          select.dispatchEvent(new Event('change', { bubbles: true }));
          if (select.multiple) { render(); search.focus(); }
          else { details.open = false; summary.focus(); }
        });
        list.append(button); count++;
      }
      empty.hidden = count !== 0;
    };
    summary.addEventListener('click', event => { if (select.disabled) event.preventDefault(); });
    details.addEventListener('toggle', () => { wrapper.classList.toggle('is-open', details.open); if (details.open) { search.value = ''; render(); search.focus(); } });
    details.addEventListener('keydown', event => {
      if (event.key === 'Escape' && details.open) { event.stopPropagation(); details.open = false; summary.focus(); }
    });
    search.addEventListener('input', render);
    search.addEventListener('keydown', event => {
      if (event.key === 'Enter' || event.key === 'ArrowDown') {
        event.preventDefault();
        const first = list.querySelector('button:not(:disabled)');
        if (event.key === 'Enter') first?.click(); else first?.focus();
      }
    });
    select.addEventListener('change', updateSummary);
    select.addEventListener('searchable-options-change', () => { updateSummary(); if (details.open) render(); });
    select.addEventListener('candidate-options-change', () => { updateSummary(); if (details.open) render(); });
    select.addEventListener('invalid', event => {
      event.preventDefault(); error.textContent = select.validationMessage; error.hidden = false;
      summary.setAttribute('aria-invalid', 'true'); summary.focus();
    });
    if (label) label.addEventListener('click', event => { if (!wrapper.contains(event.target)) { event.preventDefault(); summary.focus(); } });
    select.form?.addEventListener('reset', () => setTimeout(updateSummary, 0));
    new MutationObserver(updateSummary).observe(select, { attributes: true, attributeFilter: ['disabled', 'required'] });
    menu.append(search, list, empty); details.append(summary, menu); wrapper.append(details, error); select.after(wrapper);
    updateSummary();
  }
  const scan = root => {
    if (root.nodeType !== Node.ELEMENT_NODE) return;
    if (root.matches('select')) enhance(root);
    root.querySelectorAll('select').forEach(enhance);
  };
  // Custom dropdowns should behave like native selects when focus or a click leaves them.
  const dropdowns = '.searchable-select, .candidate-search-select, .jb-search-select, .jb-skill-picker';
  document.addEventListener('focusout', event => {
    const wrapper = event.target.closest(dropdowns);
    if (!wrapper || wrapper.contains(event.relatedTarget)) return;
    window.setTimeout(() => {
      if (!wrapper.contains(document.activeElement)) {
        const details = wrapper.querySelector('details');
        if (details) details.open = false;
      }
    }, 0);
  });
  document.addEventListener('pointerdown', event => {
    document.querySelectorAll(dropdowns).forEach(wrapper => {
      if (!wrapper.contains(event.target)) {
        const details = wrapper.querySelector('details');
        if (details) details.open = false;
      }
    });
  });
  scan(document.body);
  new MutationObserver(records => records.forEach(record => {
    if (record.target instanceof HTMLSelectElement) enhance(record.target);
    else if (record.target instanceof HTMLOptGroupElement && record.target.parentElement instanceof HTMLSelectElement) enhance(record.target.parentElement);
    record.addedNodes.forEach(scan);
  })).observe(document.body, { childList: true, subtree: true });
})();
