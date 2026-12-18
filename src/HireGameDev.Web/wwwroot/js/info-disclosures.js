// Progressive enhancement: without JavaScript all explanatory text remains visible.
(() => {
    const selector = '.c-hint, .jw-help, .jw-note, .swj-footnote, .ap-rail-note, .ar-form-hint, .c-alert--info[role="note"]';
    let counter = 0;
    document.querySelectorAll(selector).forEach((note) => {
        // Never conceal live feedback, validation, consent, interactive controls or dynamic counters.
        if (!note.textContent.trim() || note.closest('[role="alert"], [role="status"], [aria-live], dialog, [data-no-info-disclosure]') ||
            note.matches('[data-bio-count], [data-no-info-disclosure]') ||
            note.querySelector('a, button, input, select, textarea, form, [aria-live], [data-bio-count], [asp-validation-for]') ||
            note.classList.contains('field-validation-error') || note.closest('.field-validation-error') ||
            note.querySelector(selector)) return;

        const button = document.createElement('button');
        button.type = 'button';
        button.className = 'hgd-info-toggle';
        button.textContent = 'i';
        const label = note.parentElement?.querySelector('label, legend, h2, h3')?.textContent.trim();
        button.setAttribute('aria-label', label ? `Show information: ${label}` : 'Show information');
        button.setAttribute('aria-expanded', 'false');
        if (!note.id) {
            do { counter += 1; } while (document.getElementById(`hgd-info-${counter}`));
            note.id = `hgd-info-${counter}`;
        }
        note.classList.add('hgd-info-content');
        button.setAttribute('aria-controls', note.id);
        note.before(button);
        note.hidden = true;
        button.addEventListener('click', () => {
            const expanded = button.getAttribute('aria-expanded') === 'true';
            button.setAttribute('aria-expanded', String(!expanded));
            button.setAttribute('aria-label', `${expanded ? 'Show' : 'Hide'} information${label ? `: ${label}` : ''}`);
            note.hidden = expanded;
        });
    });
})();
