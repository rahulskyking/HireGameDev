// Keep the public job search location filter consistent with remote work.
// Long dropdowns are enhanced by the shared searchable-selects script.
window.initJobFilterSelects = () => {
  const workMode = document.getElementById('WorkMode');
  const city = document.getElementById('CityId');
  const country = document.getElementById('CityCountry');
  const countryField = document.getElementById('city-country-field');
  if (!workMode || !city || workMode.dataset.cityFilterBound) return;
  workMode.dataset.cityFilterBound = 'true';
  if (country && countryField) {
    const filterCities = () => {
      const selectedCountry = country.value.toUpperCase();
      for (const option of city.options) {
        const code = (option.dataset.country || '').toUpperCase();
        // Keep the blank choice and any unavailable selected city accessible.
        option.hidden = !!code && !!selectedCountry && code !== selectedCountry;
      }
      if (city.selectedOptions[0]?.hidden) {
        city.value = '';
        city.dispatchEvent(new Event('change', { bubbles: true }));
      }
      city.dispatchEvent(new Event('searchable-options-change', { bubbles: true }));
    };
    country.addEventListener('change', filterCities);
    filterCities();
    countryField.hidden = false;
  }
  workMode.addEventListener('change', () => {
    if (workMode.value === 'Remote' && city.value) {
      city.value = '';
      city.dispatchEvent(new Event('change', { bubbles: true }));
    }
  });
};
window.initJobFilterSelects();
