(() => {
  const form = document.querySelector('[data-profile-step-form]');
  if (!form) return;
  function enhance(select) {
    if (select.dataset.searchEnhanced || select.multiple || select.required || select.options.length <= 5 || select.closest('template')) return;
    const field = select.closest('.c-field');
    if (!field) return;
    const label = field.querySelector('label');
    const name = label?.textContent.trim() || 'options';
    const wrapper = document.createElement('div');
    wrapper.className = 'candidate-search-select';
    const details = document.createElement('details');
    const summary = document.createElement('summary');
    const menu = document.createElement('div');
    menu.className = 'candidate-search-menu';
    const search = document.createElement('input');
    search.type = 'search'; search.className = 'c-input'; search.autocomplete = 'off';
    search.placeholder = `Search ${name.toLowerCase()}`;
    search.setAttribute('aria-label', `Search ${name.toLowerCase()}`);
    const list = document.createElement('div'); list.className = 'candidate-search-options';
    const empty = document.createElement('p'); empty.textContent = 'No matching options.'; empty.hidden = true;
    const entries = Array.from(select.options).map(option => {
      const button = document.createElement('button');
      button.type = 'button'; button.textContent = option.textContent;
      button.disabled = option.disabled;
      button.addEventListener('click', () => {
        select.value = option.value;
        select.dispatchEvent(new Event('change', { bubbles: true }));
        details.open = false; summary.focus();
      });
      list.append(button); return { option, button };
    });
    function update() {
      summary.textContent = select.selectedOptions[0]?.textContent || 'Choose an option';
      summary.setAttribute('aria-label', `${name}: ${summary.textContent}`);
      entries.forEach(({ option, button }) => { button.setAttribute('aria-pressed', String(option.selected)); button.disabled = option.disabled; });
    }
    function filterOptions() {
      const term = search.value.trim().toLocaleLowerCase(); let count = 0;
      entries.forEach(({ option, button }) => { button.hidden = option.hidden || !(option.textContent + " " + (option.dataset.searchKeywords || "")).toLocaleLowerCase().includes(term); if (!button.hidden) count++; });
      empty.hidden = count !== 0;
    }
    search.addEventListener('input', filterOptions);
    select.addEventListener('candidate-options-change', () => { filterOptions(); update(); });
    search.addEventListener('keydown', event => { if (event.key === 'Enter') event.preventDefault(); });
    details.addEventListener('keydown', event => {
      if (event.key === 'Escape' && details.open) { event.stopPropagation(); details.open = false; summary.focus(); }
    });
    select.addEventListener('change', update);
    menu.append(search, list, empty); details.append(summary, menu); wrapper.append(details);
    select.after(wrapper); select.hidden = true; select.dataset.searchEnhanced = 'true'; update();
  }
  function scan() { form.querySelectorAll('select').forEach(enhance); }
  scan();
  new MutationObserver(scan).observe(form, { childList: true, subtree: true });
})();
