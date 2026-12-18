const STATUSES = ['Submitted', 'Assigned', 'InProgress', 'PendingVerification', 'Closed', 'Invalid'];
const PRIORITIES = ['Low', 'Medium', 'High', 'Critical'];
const TICKET_SAMPLES = [];

function buildMenu(menuId, ddId, defaultText, items) {
    const list = [{ val: '', label: defaultText }, ...items.map(v => ({ val: v, label: v }))];
    document.getElementById(menuId).innerHTML = list.map((it, i) =>
        `<button type="button" class="dd-item${i === 0 ? ' selected' : ''}" data-val="${it.val}" onclick="pick('${ddId}','${it.val}','${it.label}',this)">${it.label}</button>`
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
    const filtered = TICKET_SAMPLES.filter(t => (!st || t.status === st) && (!pr || t.priority === pr));
    const tbody = document.getElementById('ticketBody');
    const detailsUrl = tbody.dataset.detailsUrl;

    if (filtered.length === 0) {
        tbody.innerHTML = `<tr><td colspan="8" class="empty-state">No assigned tickets found for the selected filter.</td></tr>`;
    } else {
        tbody.innerHTML = filtered.map(t => `
            <tr>
                <td class="col-code"><a href="${detailsUrl}?tracking=${encodeURIComponent(t.code)}" class="track-link">${t.code}</a></td>
                <td>${t.title}</td>
                <td>${t.location}</td>
                <td>${t.category}</td>
                <td><span class="tag">${t.priority}</span></td>
                <td><span class="tag">${t.status}</span></td>
                <td class="col-date">${t.created}</td>
                <td class="col-center"><a href="${detailsUrl}?tracking=${encodeURIComponent(t.code)}" class="view-btn">Details</a></td>
            </tr>`).join('');
    }

    document.getElementById('countBadge').innerHTML = `Showing <strong>${filtered.length}</strong> assigned ${filtered.length === 1 ? 'ticket' : 'tickets'}`;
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
    if (!e.target.closest('.select-field')) {
        document.querySelectorAll('.select-field.open').forEach(x => x.classList.remove('open'));
    }
});

buildMenu('statusMenu', 'statusDD', 'All statuses', STATUSES);
buildMenu('prioMenu', 'prioDD', 'All priorities', PRIORITIES);

const q = new URLSearchParams(location.search);
if (q.get('status')) pick('statusDD', q.get('status'), q.get('status'), document.querySelector(`#statusMenu [data-val="${CSS.escape(q.get('status'))}"]`));
if (q.get('priority')) pick('prioDD', q.get('priority'), q.get('priority'), document.querySelector(`#prioMenu [data-val="${CSS.escape(q.get('priority'))}"]`));
renderTickets();