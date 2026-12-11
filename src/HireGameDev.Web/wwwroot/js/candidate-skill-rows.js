(() => {
  const editor = document.querySelector('[data-skill-editor]');
  if (!editor) return;
  const form = editor.querySelector('[data-skills-form]');
  const host = editor.querySelector('[data-skill-rows]');
  const rowTemplate = document.getElementById('candidate-skill-row-template');
  const optionsTemplate = document.getElementById('candidate-skill-options');
  if (!form || !host || !rowTemplate || !optionsTemplate) return;
  const catalog = Array.from(optionsTemplate.content.querySelectorAll('option')).map(option => ({
    id: option.value, name: option.dataset.name, category: option.dataset.category,
    terms: (option.dataset.keywords || '').toLocaleLowerCase()
  }));
  const rows = () => Array.from(host.querySelectorAll('[data-skill-row]'));
  const status = editor.querySelector('[data-skill-status]');
  const getInput = row => row.querySelector('[data-skill-query]');
  const getId = row => row.querySelector('[data-field="SkillId"]');
  const hasId = row => Number(getId(row).value) > 0;
  function closeAll(except) {
    rows().forEach(row => { if (row !== except) row.querySelector('[data-skill-suggestions]').hidden = true; });
  }
  function sync() {
    const all = rows();
    let primary = 0;
    all.forEach((row, i) => {
      row.querySelector('[data-skill-index]').textContent = String(i + 1);
      const skillInput = getInput(row);
      skillInput.readOnly = false;
      const panel = row.querySelector('[data-skill-suggestions]');
      panel.id = `skill-suggestions-${i}`;
      panel.setAttribute('role', 'region');
      panel.setAttribute('aria-label', `Suggestions for skill ${i + 1}`);
      skillInput.setAttribute('aria-controls', panel.id);
      row.querySelector('[data-skill-remove]').disabled = false;
      row.querySelectorAll('[data-field]').forEach(field => { field.name = `Step3.Skills[${i}].${field.dataset.field}`; });
      const controls = [['[data-skill-query]', 'name'], ['[data-field="Proficiency"]', 'level'], ['[data-field="YearsUsed"]', 'years'], ['[data-field="LastUsedYear"]', 'last']];
      controls.forEach(([selector, suffix]) => {
        const control = row.querySelector(selector);
        const label = control.closest('.c-field')?.querySelector('label');
        control.id = `skill-${suffix}-${i}`;
        if (label) label.htmlFor = control.id;
      });
      row.querySelector('[data-skill-remove]').setAttribute('aria-label', `Remove ${hasId(row) ? getInput(row).value : 'skill ' + (i + 1)}`);
      if (row.querySelector('[data-skill-primary]').checked) primary++;
    });
    all.forEach(row => { const box = row.querySelector('[data-skill-primary]'); box.disabled = !box.checked && primary >= 5; });
    editor.querySelector('[data-skill-count]').textContent = `${all.filter(hasId).length} / 25`;
    editor.querySelector('[data-primary-count]').textContent = `${primary} / 5 primary`;
    editor.querySelector('[data-skill-add-row]').disabled = all.length >= 25;
    editor.querySelector('[data-skill-empty]').hidden = all.length > 0;
  }
  function showSuggestions(row) {
    closeAll(row);
    const input = getInput(row);
    const panel = row.querySelector('[data-skill-suggestions]');
    const list = row.querySelector('[data-skill-options]');
    const query = input.value.trim().toLocaleLowerCase();
    const current = getId(row).value;
    const used = new Set(rows().filter(r => r !== row).map(r => getId(r).value).filter(Boolean));
    const matches = catalog.filter(item => !used.has(item.id) && (!query || item.terms.includes(query))).slice(0, 8);
    list.replaceChildren();
    matches.forEach(item => {
      const button = document.createElement('button');
      button.type = 'button'; button.className = 'skill-suggestion'; button.dataset.skillChoice = item.id;
      const name = document.createElement('span'); name.textContent = item.name;
      const category = document.createElement('span'); category.className = 'skill-suggestion-category'; category.textContent = item.category;
      button.append(name, category); list.append(button);
    });
    row.querySelector('[data-skill-no-results]').hidden = matches.length > 0;
    status.textContent = matches.length ? `${matches.length} suggestions available.` : 'No available skills found.';
    panel.hidden = false;
    // Retain the original selection until the user actually changes the text.
    if (current && !catalog.some(item => item.id === current)) panel.hidden = true;
  }
  function choose(row, id) {
    const item = catalog.find(value => value.id === id);
    if (!item || rows().some(other => other !== row && getId(other).value === id)) return;
    getId(row).value = item.id; getInput(row).value = item.name;
    row.querySelector('[data-skill-evidence]').hidden = row.dataset.originalId !== item.id;
    row.querySelector('[data-skill-error]').hidden = true;
    getInput(row).removeAttribute('aria-invalid');
    row.querySelector('[data-skill-suggestions]').hidden = true;
    sync();
    getInput(row).focus();
    // Programmatic changes must update the unsaved-changes indicator.
    getId(row).dispatchEvent(new Event('change', { bubbles: true }));
    status.textContent = item.name + ' selected.';
  }
  form.addEventListener('click', event => {
    const add = event.target.closest('[data-skill-add-row]');
    if (add && !add.disabled) {
      host.append(rowTemplate.content.cloneNode(true)); sync();
      getInput(rows()[rows().length - 1]).focus(); return;
    }
    const remove = event.target.closest('[data-skill-remove]');
    if (remove) {
      const row = remove.closest('[data-skill-row]');
      const name = getInput(row).value || 'Skill';
      row.remove(); sync(); editor.querySelector('[data-skill-add-row]').focus();
      status.textContent = name + ' removed.'; return;
    }
    const choice = event.target.closest('[data-skill-choice]');
    if (choice) choose(choice.closest('[data-skill-row]'), choice.dataset.skillChoice);
  });
  form.addEventListener('input', event => {
    if (!event.target.matches('[data-skill-query]')) return;
    const row = event.target.closest('[data-skill-row]');
    getId(row).value = '';
    row.querySelector('[data-skill-evidence]').hidden = true;
    row.querySelector('[data-skill-error]').hidden = true;
    event.target.removeAttribute('aria-invalid');
    sync(); showSuggestions(row);
  });
  form.addEventListener('change', event => { if (event.target.matches('[data-skill-primary]')) sync(); });
  form.addEventListener('focusin', event => {
    const row = event.target.closest('[data-skill-row]');
    if (!row) { closeAll(); return; }
    closeAll(row);
    if (event.target.matches('[data-skill-query]') && !hasId(row)) showSuggestions(row);
  });
  form.addEventListener('focusout', event => {
    const row = event.target.closest('[data-skill-row]');
    if (row && !row.contains(event.relatedTarget)) { row.querySelector('[data-skill-suggestions]').hidden = true; }
  });
  form.addEventListener('keydown', event => {
    const row = event.target.closest('[data-skill-row]');
    if (!row) return;
    const input = getInput(row), panel = row.querySelector('[data-skill-suggestions]');
    const choices = Array.from(row.querySelectorAll('[data-skill-choice]'));
    if (event.target === input && event.key === 'Enter') {
      event.preventDefault();
      if (panel.hidden) showSuggestions(row); else if (choices.length) choose(row, choices[0].dataset.skillChoice);
    } else if (event.target === input && event.key === 'ArrowDown') {
      event.preventDefault(); if (panel.hidden) showSuggestions(row); row.querySelector('[data-skill-choice]')?.focus();
    } else if (event.target.matches('[data-skill-choice]') && ['ArrowDown', 'ArrowUp'].includes(event.key)) {
      event.preventDefault(); const i = choices.indexOf(event.target);
      if (event.key === 'ArrowUp' && i === 0) input.focus();
      else choices[Math.max(0, Math.min(choices.length - 1, i + (event.key === 'ArrowDown' ? 1 : -1)))]?.focus();
    } else if (event.key === 'Escape' && !panel.hidden) {
      event.preventDefault(); event.stopPropagation(); input.focus(); panel.hidden = true;
    }
  });
  form.addEventListener('submit', event => {
    const invalid = rows().find(row => !hasId(row));
    if (invalid) {
      event.preventDefault(); invalid.querySelector('[data-skill-error]').hidden = false;
      getInput(invalid).setAttribute('aria-invalid', 'true'); getInput(invalid).focus();
    }
  });
  sync();
})();
