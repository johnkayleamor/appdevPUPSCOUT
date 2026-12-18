
function markAllRead() {
    document.querySelectorAll('.notif-item.unread').forEach(function (el) {
        el.classList.remove('unread');
    });
    document.getElementById('unreadText').textContent = 'All caught up';
}