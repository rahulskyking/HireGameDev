(() => {
  const country = document.getElementById('candidate-country');
  const countryField = document.getElementById('candidate-country-field');
  const city = document.getElementById('candidate-city');
  const cityField = document.getElementById('candidate-city-field');
  if (!country || !countryField || !city || !cityField) return;
  // Keep an unavailable saved city visible so it can be corrected, never silently cleared on load.
  const unavailable = city.value && !city.selectedOptions[0]?.dataset.country;
  function update(resetCity) {
    const code = country.value.toUpperCase();
    if (resetCity) { city.value = ''; city.dispatchEvent(new Event('change', { bubbles: true })); }
    Array.from(city.options).forEach(option => {
      option.hidden = !!option.dataset.country && option.dataset.country.toUpperCase() !== code;
    });
    cityField.hidden = !code && !(unavailable && !resetCity);
    city.dispatchEvent(new Event('candidate-options-change'));
  }
  country.addEventListener('change', () => update(true));
  update(false);
  countryField.hidden = false;
})();
