const STATUSES = ['Pending', 'Assigned', 'InProgress', 'PendingVerification', 'Closed', 'InvalidSpam'];
const PRIORITIES = ['Low', 'Medium', 'High', 'Critical'];

function buildMenu(menuId, ddId, defaultText, items) {
    const list = [{ val: '', label: defaultText }, ...items.map(v => ({ val: v, label: v }))];
    document.getElementById(menuId).innerHTML = list.map((it, i) =>
        `<button type="button" class="dd-item${i === 0 ? ' selected' : ''}" data-dropdown-id="${ddId}" data-value="${it.val}" data-label="${it.label}">${it.label}</button>`
    ).join('');
}

function toggleDD(id) {
    const el = document.getElementById(id);
    const open = el.classList.contains('open');
    document.querySelectorAll('.select-field.open').forEach(x => x.classList.remove('open'));
    if (!open) el.classList.add('open');
}

function pick(ddId, val, label, btn) {
    const box = document.getElementById(ddId);
    box.querySelector('input').value = val;
    box.querySelector('.dd-label').textContent = label;
    box.querySelectorAll('.dd-item').forEach(b => b.classList.remove('selected'));
    if (btn) btn.classList.add('selected');
    box.classList.remove('open');
}

function renderTickets() {
    const st = document.getElementById('statusVal').value;
    const pr = document.getElementById('prioVal').value;
    const tbody = document.getElementById('ticketBody');
    if (!tbody) return;

    let shown = 0;
    tbody.querySelectorAll('tr[data-status]').forEach(row => {
        const matchStatus = !st || row.getAttribute('data-status') === st;
        const matchPriority = !pr || row.getAttribute('data-priority') === pr;
        const match = matchStatus && matchPriority;
        row.hidden = !match;
        if (match) shown++;
    });

    const emptyRow = tbody.querySelector('[data-empty]');
    if (emptyRow) emptyRow.hidden = shown > 0;

    const countBadge = document.getElementById('countBadge');
    if (countBadge) {
        countBadge.innerHTML = `Showing <strong>${shown}</strong> assigned ${shown === 1 ? 'ticket' : 'tickets'}`;
    }
}

function applyFilters(e) {
    e.preventDefault();
    renderTickets();
    const url = new URL(location.href);
    [['status', 'statusVal'], ['priority', 'prioVal']].forEach(([k, id]) => {
        const v = document.getElementById(id).value;
        v ? url.searchParams.set(k, v) : url.searchParams.delete(k);
    });
    history.replaceState({}, '', url);
}

function resetFilters() {
    pick('statusDD', '', 'All statuses', document.querySelector('#statusMenu .dd-item'));
    pick('prioDD', '', 'All priorities', document.querySelector('#prioMenu .dd-item'));
    const url = new URL(location.href);
    ['status', 'priority'].forEach(k => url.searchParams.delete(k));
    history.replaceState({}, '', url);
    renderTickets();
}

document.addEventListener('click', e => {
    const toggle = e.target.closest('[data-dropdown-toggle]');
    if (toggle) {
        toggleDD(toggle.dataset.dropdownToggle);
        return;
    }

    const item = e.target.closest('.dd-item[data-dropdown-id]');
    if (item) {
        pick(item.dataset.dropdownId, item.dataset.value, item.dataset.label, item);
        return;
    }

    if (!e.target.closest('.select-field')) {
        document.querySelectorAll('.select-field.open').forEach(x => x.classList.remove('open'));
    }
});

document.getElementById('ticketForm')?.addEventListener('submit', applyFilters);
document.getElementById('resetFiltersBtn')?.addEventListener('click', resetFilters);

buildMenu('statusMenu', 'statusDD', 'All statuses', STATUSES);
buildMenu('prioMenu', 'prioDD', 'All priorities', PRIORITIES);

const q = new URLSearchParams(location.search);
if (q.get('status')) pick('statusDD', q.get('status'), q.get('status'), document.querySelector(`#statusMenu [data-value="${CSS.escape(q.get('status'))}"]`));
if (q.get('priority')) pick('prioDD', q.get('priority'), q.get('priority'), document.querySelector(`#prioMenu [data-value="${CSS.escape(q.get('priority'))}"]`));
renderTickets();
