// Add a search field without replacing the native control, its validation or form value.
(() => {
  function enhance(select) {
    if (select.dataset.nativeSearch || select.hidden || select.closest('template') || select.matches('[data-job-skill-picker]') || Array.from(select.options).filter(o => o.value).length <= 5) return;
    select.dataset.nativeSearch = 'true';
    const name = select.labels?.[0]?.textContent.trim() || select.getAttribute('aria-label') || 'options';
    const search = document.createElement('input');
    search.type = 'search';
    search.className = 'c-input native-select-search';
    search.placeholder = `Search ${name.toLowerCase()}`;
    search.setAttribute('aria-label', `Search ${name.toLowerCase()} options`);
    search.autocomplete = 'off';
    const baseHidden = new WeakMap();
    const remember = () => Array.from(select.options).forEach(option => baseHidden.set(option, option.hidden));
    const apply = () => {
      const term = search.value.trim().toLocaleLowerCase();
      for (const option of select.options) {
        const words = `${option.textContent} ${option.dataset.searchKeywords || ''}`.toLocaleLowerCase();
        option.hidden = !!baseHidden.get(option) || (!!option.value && !option.selected && !words.includes(term));
      }
    };
    remember();
    search.disabled = select.disabled;
    search.addEventListener('input', apply);
    select.addEventListener('change', apply);
    search.addEventListener('keydown', event => { if (event.key === 'Enter') { event.preventDefault(); select.focus(); } });
    select.addEventListener('searchable-options-change', () => { remember(); apply(); });
    select.addEventListener('candidate-options-change', () => { remember(); apply(); });
    new MutationObserver(() => { search.disabled = select.disabled; }).observe(select, { attributes: true, attributeFilter: ['disabled'] });
    select.before(search);
  }
  const scan = root => {
    if (root.nodeType !== Node.ELEMENT_NODE) return;
    if (root.matches('select')) enhance(root);
    root.querySelectorAll('select').forEach(enhance);
  };
  scan(document.body);
  new MutationObserver(records => records.forEach(record => {
    if (record.target instanceof HTMLSelectElement) enhance(record.target);
    else if (record.target instanceof HTMLOptGroupElement && record.target.parentElement instanceof HTMLSelectElement) enhance(record.target.parentElement);
    record.addedNodes.forEach(scan);
  }))
    .observe(document.body, { childList: true, subtree: true });
})();
