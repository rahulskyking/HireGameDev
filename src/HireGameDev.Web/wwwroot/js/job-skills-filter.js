window.initJobSkillsFilter = () => {
  const select = document.getElementById('SkillIds');
  const picker = document.querySelector('.jb-skill-picker');
  if (!select || !picker) return;

  const details = picker.querySelector('details');
  const search = picker.querySelector('#skill-search');
  const list = picker.querySelector('.jb-skill-options');
  const summary = picker.querySelector('.jb-skill-summary');
  const empty = picker.querySelector('.jb-skill-empty');
  const help = document.getElementById('skills-help');
  const options = Array.from(select.options);
  const entries = options.map(option => {
    const label = document.createElement('label');
    const checkbox = document.createElement('input');
    const name = document.createElement('span');
    checkbox.type = 'checkbox';
    checkbox.checked = option.selected;
    name.textContent = option.textContent;
    label.append(checkbox, name);
    list.append(label);
    checkbox.addEventListener('change', () => { option.selected = checkbox.checked; select.dispatchEvent(new Event('change', { bubbles: true })); });
    return { option, label, checkbox };
  });
  function update() {
    const selected = entries.filter(entry => entry.option.selected).length;
    summary.textContent = selected ? `${selected} selected` : 'Choose skills';
    details.querySelector('summary').setAttribute('aria-label', `Skills: ${summary.textContent}`);
    entries.forEach(entry => { entry.checkbox.disabled = selected >= 12 && !entry.option.selected; });
  }
  select.addEventListener('change', () => {
    entries.forEach(entry => { entry.checkbox.checked = entry.option.selected; });
    update();
  });
  search.addEventListener('input', () => {
    const term = search.value.trim().toLocaleLowerCase();
    let visible = 0;
    entries.forEach(entry => {
      const matches = entry.option.textContent.toLocaleLowerCase().includes(term);
      entry.label.hidden = !matches;
      if (matches) visible++;
    });
    empty.hidden = visible !== 0;
  });
  search.addEventListener('keydown', event => { if (event.key === 'Enter') event.preventDefault(); });
  details.addEventListener('keydown', event => {
    if (event.key === 'Escape' && details.open) { event.stopPropagation(); details.open = false; details.querySelector('summary').focus(); }
  });
  update();
  select.hidden = true;
  const fieldLabel = select.previousElementSibling;
  if (fieldLabel?.tagName === 'LABEL') {
    fieldLabel.removeAttribute('for');
    fieldLabel.addEventListener('click', () => details.querySelector('summary').focus());
  }
  help.textContent = 'Jobs must include all selected skills. Choose up to 12.';
  picker.hidden = false;
};
window.initJobSkillsFilter();
