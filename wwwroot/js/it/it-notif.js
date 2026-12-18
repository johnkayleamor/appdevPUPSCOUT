document.addEventListener('DOMContentLoaded', function () {
  const markAllReadBtn = document.getElementById('markAllReadBtn');
  const unreadText = document.getElementById('unreadText');

  function updateUnreadCount() {
    if (!unreadText) return;
    const count = document.querySelectorAll('.notif-item.unread').length;
    unreadText.textContent = count > 0
      ? count + ' unread report alert' + (count > 1 ? 's' : '')
      : 'All caught up';
  }

  if (markAllReadBtn) {
    markAllReadBtn.addEventListener('click', function () {
      document.querySelectorAll('.notif-item.unread').forEach(function (el) {
        el.classList.remove('unread');
      });
      if (unreadText) {
        unreadText.textContent = 'All caught up';
      }
    });
  }

  updateUnreadCount();
});