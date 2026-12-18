(() => {
  const input = document.querySelector('[data-job-search]');
  const wrapper = document.querySelector('[data-job-search-wrap]');
  if (!input || !wrapper) return;
  const jobs = Array.from(document.querySelectorAll('[data-search-job]'));
  const empty = document.querySelector('[data-job-search-empty]');
  if (!jobs.length) return;
  wrapper.hidden = false;
  input.addEventListener('input', () => {
    const term = input.value.trim().toLocaleLowerCase();
    let visible = 0;
    jobs.forEach(job => { job.hidden = !job.dataset.jobTitle.toLocaleLowerCase().includes(term); if (!job.hidden) visible++; });
    empty.hidden = visible !== 0;
  });
})();
