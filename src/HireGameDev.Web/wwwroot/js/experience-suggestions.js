(() => {
  const host = document.querySelector('[data-company-suggestions-url]');
  if (!host) return;
  const form = host.closest('form');
  const token = form?.querySelector('input[name="__RequestVerificationToken"]')?.value;
  const roles = ['Gameplay Programmer', 'Game Programmer', 'Engine Programmer', 'Graphics Programmer', 'AI Programmer', 'Network Programmer', 'Tools Programmer', 'Technical Director', 'Game Designer', 'Level Designer', 'Systems Designer', 'Narrative Designer', 'UI/UX Designer', '3D Artist', '2D Artist', 'Character Artist', 'Environment Artist', 'Technical Artist', 'Concept Artist', 'Animator', 'VFX Artist', 'Art Director', 'Sound Designer', 'Audio Programmer', 'Composer', 'QA Tester', 'QA Engineer', 'Game Producer', 'Project Manager', 'Community Manager', 'Live Operations Specialist'];
  let serial = 0;
  const states = new WeakMap();
  function setup(input) {
    if (states.has(input)) return states.get(input);
    const id = `experience-suggestions-${++serial}`;
    const list = document.createElement('ul');
    list.id = id;
    list.className = 'experience-suggestions';
    list.setAttribute('role', 'listbox');
    list.hidden = true;
    input.parentElement.classList.add('experience-suggestion-field');
    input.parentElement.append(list);
    input.id = `${id}-input`;
    const label = input.parentElement.querySelector('label');
    if (label) label.htmlFor = input.id;
    input.setAttribute('role', 'combobox');
    input.setAttribute('aria-autocomplete', 'list');
    input.setAttribute('aria-expanded', 'false');
    input.setAttribute('aria-controls', id);
    const state = { list, timer: 0, version: 0, active: -1, controller: null };
    states.set(input, state);
    return state;
  }
  function close(input, state) {
    state.list.hidden = true;
    input.setAttribute('aria-expanded', 'false');
    input.removeAttribute('aria-activedescendant');
    state.active = -1;
  }
  function show(input, state, values) {
    state.list.replaceChildren();
    values.forEach((value, index) => {
      const item = document.createElement('li');
      item.id = `${state.list.id}-${index}`;
      item.setAttribute('role', 'option');
      item.textContent = value;
      state.list.append(item);
    });
    if (!values.length || document.activeElement !== input) return close(input, state);
    state.list.hidden = false;
    input.setAttribute('aria-expanded', 'true');
  }
  function choose(input, state, item) {
    input.value = item.textContent;
    state.version++;
    state.controller?.abort();
    close(input, state);
    state.list.replaceChildren();
    input.dispatchEvent(new Event('input', { bubbles: true }));
    // The synthetic input updates form state but should not immediately reopen suggestions.
    clearTimeout(state.timer);
    state.version++;
    state.controller?.abort();
    close(input, state);
    state.list.replaceChildren();
  }
  host.addEventListener('input', event => {
    const input = event.target;
    if (!(input instanceof HTMLInputElement) || !['CompanyName', 'Title'].includes(input.dataset.field)) return;
    const state = setup(input);
    clearTimeout(state.timer);
    state.controller?.abort();
    const version = ++state.version;
    const query = input.value.trim();
    close(input, state);
    state.list.replaceChildren();
    if (query.length < 2) return;
    if (input.dataset.field === 'Title') {
      show(input, state, roles.filter(role => role.toLowerCase().includes(query.toLowerCase())).slice(0, 10));
      return;
    }
    if (!token || query.length < 4 || query.length > 80) return;
    state.timer = setTimeout(async () => {
      state.controller = new AbortController();
      const body = new URLSearchParams({ query, __RequestVerificationToken: token });
      try {
        const response = await fetch(host.dataset.companySuggestionsUrl, { method: 'POST', body, signal: state.controller.signal });
        if (!response.ok) return;
        const values = await response.json();
        if (version === state.version && Array.isArray(values)) show(input, state, values.filter(v => typeof v === 'string'));
      } catch (_) { /* Manual entry remains available. */ }
    }, 600);
  });
  host.addEventListener('keydown', event => {
    const input = event.target;
    const state = states.get(input);
    if (!state || state.list.hidden) return;
    const items = Array.from(state.list.children);
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      state.active = event.key === 'ArrowDown' ? Math.min(state.active + 1, items.length - 1) : Math.max(state.active - 1, 0);
      items.forEach((item, i) => item.setAttribute('aria-selected', String(i === state.active)));
      input.setAttribute('aria-activedescendant', items[state.active].id);
      items[state.active].scrollIntoView({ block: 'nearest' });
    } else if (event.key === 'Enter' && state.active >= 0) {
      event.preventDefault(); choose(input, state, items[state.active]);
    } else if (event.key === 'Escape') { event.preventDefault(); close(input, state); state.list.replaceChildren(); }
  });
  host.addEventListener('pointerdown', event => {
    const item = event.target.closest('[role="option"]');
    if (!item || !host.contains(item)) return;
    const input = item.parentElement.parentElement.querySelector('input[data-field]');
    if (!input) return;
    event.preventDefault(); choose(input, states.get(input), item); input.focus();
  });
  // Losing focus (including when opening developer tools) should not cancel an
  // in-flight request. Keep the results for when the user returns to the field.
  host.addEventListener('focusout', event => {
    const state = states.get(event.target);
    if (state) close(event.target, state);
  });
  host.addEventListener('focusin', event => {
    const state = states.get(event.target);
    if (state && state.list.children.length) {
      state.list.hidden = false;
      event.target.setAttribute('aria-expanded', 'true');
    }
  });
})();
