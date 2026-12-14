// Keep the public job search location filter consistent with remote work.
// Long dropdowns are enhanced by the shared searchable-selects script.
window.initJobFilterSelects = () => {
  const workMode = document.getElementById('WorkMode');
  const city = document.getElementById('CityId');
  if (!workMode || !city || workMode.dataset.cityFilterBound) return;
  workMode.dataset.cityFilterBound = 'true';
  workMode.addEventListener('change', () => {
    if (workMode.value === 'Remote' && city.value) {
      city.value = '';
      city.dispatchEvent(new Event('change', { bubbles: true }));
    }
  });
};
window.initJobFilterSelects();
