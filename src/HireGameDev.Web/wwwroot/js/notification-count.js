(() => {
  const badge = document.querySelector('[data-notification-count]');
  if (!badge) return;
  fetch(badge.dataset.notificationCount, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
    .then(response => response.ok ? response.json() : null)
    .then(data => {
      if (!data || !Number.isInteger(data.unread) || data.unread <= 0) return;
      badge.textContent = data.unread > 99 ? '99+' : String(data.unread);
      badge.hidden = false;
      badge.parentElement.setAttribute('aria-label', `Notifications, ${data.unread} unread`);
    }).catch(() => {});
})();
