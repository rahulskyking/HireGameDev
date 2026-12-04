window.initJobFilterSelects = () => {
  const form = document.querySelector('.jb-filter-form');
  if (!form) return;
  form.querySelectorAll('select:not([multiple])').forEach(select => {
    if (Array.from(select.options).filter(option => option.value !== '').length <= 5) return;
    const field = select.closest('.jb-field');
    const label = field.querySelector(`label[for="${select.id}"]`);
    const wrapper = document.createElement('div');
    wrapper.className = 'jb-search-select';
    const details = document.createElement('details');
    const summary = document.createElement('summary');
    const menu = document.createElement('div');
    menu.className = 'jb-search-select-menu';
    const searchLabel = document.createElement('label');
    searchLabel.textContent = `Search ${label.textContent.toLowerCase()}`;
    const search = document.createElement('input');
    search.type = 'search'; search.className = 'c-input'; search.autocomplete = 'off';
    search.placeholder = searchLabel.textContent;
    search.id = `${select.id}-search`;
    searchLabel.htmlFor = search.id;
    const list = document.createElement('div'); list.className = 'jb-search-select-options';
    const empty = document.createElement('p'); empty.textContent = 'No matching options.'; empty.hidden = true;
    const options = Array.from(select.options).map(option => {
      const button = document.createElement('button'); button.type = 'button';
      button.textContent = option.textContent;
      button.addEventListener('click', () => {
        select.value = option.value;
        select.dispatchEvent(new Event('change', { bubbles: true }));
        details.open = false; summary.focus();
      });
      list.append(button);
      return { option, button };
    });
    const update = () => {
      summary.textContent = select.selectedOptions[0]?.textContent || 'Choose an option';
      summary.setAttribute('aria-label', `${label.textContent}: ${summary.textContent}`);
      options.forEach(({ option, button }) => { button.setAttribute('aria-pressed', String(option.selected)); });
    };
    select.addEventListener('change', update);
    search.addEventListener('input', () => {
      const term = search.value.trim().toLocaleLowerCase();
      let visible = 0;
      options.forEach(({ option, button }) => {
        button.hidden = !option.textContent.toLocaleLowerCase().includes(term);
        if (!button.hidden) visible++;
      });
      empty.hidden = visible !== 0;
    });
    search.addEventListener('keydown', event => { if (event.key === 'Enter') event.preventDefault(); });
    details.addEventListener('keydown', event => {
      if (event.key === 'Escape' && details.open) { details.open = false; summary.focus(); }
    });
    menu.append(searchLabel, search, list, empty);
    details.append(summary, menu); wrapper.append(details);
    select.after(wrapper); select.hidden = true; label.removeAttribute('for'); update();
  });
  const workMode = document.getElementById('WorkMode');
  const city = document.getElementById('CityId');
  if (workMode && city) workMode.addEventListener('change', () => {
    if (workMode.value === 'Remote' && city.value) {
      city.value = '';
      city.dispatchEvent(new Event('change', { bubbles: true }));
    }
  });
};
window.initJobFilterSelects();
