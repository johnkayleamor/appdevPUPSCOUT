const STATUSES = ['Pending', 'Assigned', 'InProgress', 'PendingVerification', 'Closed', 'InvalidSpam'];
const PRIORITIES = ['Low', 'Medium', 'High'];
const CATEGORIES = ['Hardware', 'Facility'];
const ASSIGNEES = ['Unassigned', 'itpersonnel@pup.edu.ph', 'maintenancepersonnel@pup.edu.ph'];
const TICKET_SAMPLES = [];

function buildMenu(menuId, ddId, defaultText, items) {
    const list = [{ val: '', label: defaultText }, ...items.map(v => ({ val: v, label: v }))];
    document.getElementById(menuId).innerHTML = list.map((it, i) =>
        `<button type="button" class="dd-item${i === 0 ? ' selected' : ''}" data-val="${it.val}" onclick="pick('${ddId}','${it.val}','${it.label}',this)">${it.label}</button>`
    ).join('');
}

function rowDropDown(id, name, current, items) {
    const opts = items.map(v =>
        `<button type="button" class="dd-item${v === current ? ' selected' : ''}" onclick="pick('${id}','${v}','${v}',this)">${v}</button>`
    ).join('');
    return `
        <div class="select-field" id="${id}">
            <input type="hidden" name="${name}" value="${current}" />
            <button type="button" class="dd-trigger" onclick="toggleDD('${id}')">
                <span class="dd-label">${current}</span>
                <svg class="dd-arrow" width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2"><polyline points="6 9 12 15 18 9" /></svg>
            </button>
            <div class="dd-menu">${opts}</div>
        </div>`;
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
    const cat = document.getElementById('catVal').value;
    const asg = document.getElementById('assignVal').value;
    const q = document.getElementById('searchBox').value.trim().toLowerCase();

    const filtered = TICKET_SAMPLES.filter(t =>
        (!st || t.status === st) &&
        (!pr || t.priority === pr) &&
        (!cat || t.category === cat) &&
        (!asg || t.assignee === asg) &&
        (!q || t.tracking.toLowerCase().includes(q) || t.room.toLowerCase().includes(q))
    );

    const tbody = document.getElementById('ticketsBody');
    const detailsUrl = tbody.dataset.detailsUrl;
    if (filtered.length === 0) {
        tbody.innerHTML = `<tr><td colspan="9" class="empty-state">No tickets found. Connect database records or adjust filters.</td></tr>`;
    } else {
        tbody.innerHTML = filtered.map((t, idx) => `
            <tr>
                <td><a href="${detailsUrl}?tracking=${encodeURIComponent(t.tracking)}" class="track-link">${t.tracking}</a></td>
                <td class="col-room">${t.room}</td>
                <td>${t.category}</td>
                <td><span class="tag">${t.priority}</span></td>
                <td><span class="tag">${t.status}</span></td>
                <td class="col-email">${t.reporter}</td>
                <td class="col-email">${t.assignee}</td>
                <td class="col-date">${t.date}</td>
                <td>
                    <div class="row-actions">
                        ${rowDropDown('asgDD_' + idx, 'assigneeId', t.assignee, ASSIGNEES)}
                        <button type="button" class="mini-btn btn-assign">Assign</button>
                        ${rowDropDown('priDD_' + idx, 'priority', t.priority, PRIORITIES)}
                        <button type="button" class="mini-btn btn-prio">Priority</button>
                        <input type="text" class="mini-input" placeholder="Reason (required)" />
                        <button type="button" class="mini-btn btn-spam">Invalid/Spam</button>
                    </div>
                </td>
            </tr>`).join('');
    }
    
    document.getElementById('countBadge').innerHTML = `Showing <strong>${filtered.length}</strong> ${filtered.length === 1 ? 'ticket' : 'tickets'}`;
}

function applyFilters(e) {
    e.preventDefault();
    renderTickets();
    const url = new URL(location.href);
    [['status', 'statusVal'], ['priority', 'prioVal'], ['category', 'catVal'], ['assignee', 'assignVal'], ['from', 'fromDate'], ['to', 'toDate'], ['q', 'searchBox']].forEach(([k, id]) => {
        const v = document.getElementById(id).value;
        v ? url.searchParams.set(k, v) : url.searchParams.delete(k);
    });
    history.replaceState({}, '', url);
}

function resetFilters() {
    pick('statusDD', '', 'All statuses', document.querySelector('#statusMenu .dd-item'));
    pick('prioDD', '', 'All priorities', document.querySelector('#prioMenu .dd-item'));
    pick('catDD', '', 'All categories', document.querySelector('#catMenu .dd-item'));
    pick('assignDD', '', 'All assignees', document.querySelector('#assignMenu .dd-item'));
    document.getElementById('fromDate').value = '';
    document.getElementById('toDate').value = '';
    document.getElementById('searchBox').value = '';
    const url = new URL(location.href);
    ['status', 'priority', 'category', 'assignee', 'from', 'to', 'q'].forEach(k => url.searchParams.delete(k));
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
buildMenu('catMenu', 'catDD', 'All categories', CATEGORIES);
buildMenu('assignMenu', 'assignDD', 'All assignees', ASSIGNEES);
renderTickets();