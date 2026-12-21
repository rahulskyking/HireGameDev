// Progressive enhancement for explicit UTC instants. Date-only values are never converted.
(() => {
  document.querySelectorAll('time[data-local-time][datetime]').forEach((element) => {
    const raw = element.getAttribute('datetime');
    if (!raw || !/(?:Z|[+-]\d{2}:\d{2})$/i.test(raw)) return;
    const date = new Date(raw);
    if (Number.isNaN(date.getTime())) return;
    try {
      const options = { day: 'numeric', month: 'short', year: 'numeric' };
      if (element.getAttribute('data-local-time') === 'datetime') {
        options.hour = 'numeric';
        options.minute = '2-digit';
        options.timeZoneName = 'short';
      }
      element.textContent = new Intl.DateTimeFormat(undefined, options).format(date);
    } catch (_) {
      // Leave the explicit UTC fallback untouched.
    }
  });
})();
