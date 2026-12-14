(() => {
  const country = document.getElementById('studio-country');
  const city = document.getElementById('studio-city');
  const field = document.getElementById('studio-country-field');
  if (!country || !city || !field) return;
  const updateCities = () => {
    for (const option of city.options) {
      // Keep an unavailable saved city visible until it is explicitly replaced.
      option.hidden = !!option.value && !!option.dataset.country && !!country.value && option.dataset.country !== country.value;
    }
    city.dispatchEvent(new Event('searchable-options-change'));
  };
  country.addEventListener('change', () => {
    const selected = city.selectedOptions[0];
    if (selected?.value && country.value && selected.dataset.country && selected.dataset.country !== country.value) {
      city.value = '';
      city.dispatchEvent(new Event('change', { bubbles: true }));
    }
    updateCities();
  });
  city.addEventListener('change', () => {
    const code = city.selectedOptions[0]?.dataset.country;
    if (code && country.value !== code) {
      country.value = code;
      country.dispatchEvent(new Event('change', { bubbles: true }));
    }
  });
  field.hidden = false;
  updateCities();
})();
