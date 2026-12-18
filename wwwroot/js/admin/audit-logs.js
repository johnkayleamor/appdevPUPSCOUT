const USERS = [
    'admin@pup.edu.ph', 'confirmtest@pup.edu.ph', 'itpersonnel@pup.edu.ph',
    'maintenancepersonnel@pup.edu.ph', 'newuser@pup.edu.ph', 'student@pup.edu.ph',
    'teacher@pup.edu.ph', 'testuser@pup.edu.ph'
];
const ACTIONS = [
    'Assign', 'AutoAssign', 'AutoClose', 'ChangePriority', 'ConfirmByAdmin',
    'ConfirmFix', 'Create', 'Deactivate', 'MarkInvalid', 'Reactivate',
    'RejectFix', 'RemoveComment', 'StatusChange', 'Suspend'
];
const LOG_SAMPLES = [];
const PAGE_SIZE = 4;
let currentPage = 1;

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

function renderTable() {
    const user = document.getElementById('userVal').value;
    const action = document.getElementById('actionVal').value;
    const start = document.getElementById('startDate').value;
    const end = document.getElementById('endDate').value;

    const filtered = LOG_SAMPLES.filter(r =>
        (!user || r.actor === user || r.target === user) &&
        (!action || r.action === action) &&
        (!start || r.date >= start) &&
        (!end || r.date <= end)
    );

    const totalPages = Math.max(1, Math.ceil(filtered.length / PAGE_SIZE));
    if (currentPage > totalPages) currentPage = totalPages;
    const slice = filtered.slice((currentPage - 1) * PAGE_SIZE, currentPage * PAGE_SIZE);

    const tbody = document.getElementById('auditBody');
    if (slice.length === 0) {
        tbody.innerHTML = `<tr><td colspan="7" class="empty-state">No audit log records yet.</td></tr>`;
    } else {
        tbody.innerHTML = slice.map(r => `
            <tr>
                <td class="col-id">${r.id}</td>
                <td class="col-when">${r.when}</td>
                <td class="col-actor">${r.actor}</td>
                <td><span class="act-tag">${r.action}</span></td>
                <td class="col-ticket">${r.ticket}</td>
                <td class="col-target">${r.target}</td>
                <td class="col-details">${r.details}</td>
            </tr>`).join('');
    }

    document.getElementById('countBadge').innerHTML = `Showing <strong>${filtered.length}</strong> log ${filtered.length === 1 ? 'entry' : 'entries'}`;
    document.getElementById('pageInfo').textContent = `Page ${currentPage} of ${totalPages}`;
    document.getElementById('pageBtns').innerHTML = Array.from({ length: totalPages }, (_, i) => {
        const p = i + 1;
        return `<button type="button" class="page-btn${p === currentPage ? ' active' : ''}" onclick="goPage(${p})">${p}</button>`;
    }).join('');
}

function goPage(p) {
    currentPage = p;
    renderTable();
}

function applyFilters(e) {
    e.preventDefault();
    currentPage = 1;
    renderTable();
    const url = new URL(location.href);
    [['user', 'userVal'], ['action', 'actionVal'], ['startDate', 'startDate'], ['endDate', 'endDate']].forEach(([k, id]) => {
        const v = document.getElementById(id).value;
        v ? url.searchParams.set(k, v) : url.searchParams.delete(k);
    });
    history.replaceState({}, '', url);
}

function resetFilters() {
    pick('userDD', '', 'All users', document.querySelector('#userMenu .dd-item'));
    pick('actionDD', '', 'All actions', document.querySelector('#actionMenu .dd-item'));
    document.getElementById('startDate').value = '';
    document.getElementById('endDate').value = '';
    currentPage = 1;
    const url = new URL(location.href);
    ['user', 'action', 'startDate', 'endDate'].forEach(k => url.searchParams.delete(k));
    history.replaceState({}, '', url);
    renderTable();
}

document.addEventListener('click', e => {
    if (!e.target.closest('.select-field')) {
        document.querySelectorAll('.select-field.open').forEach(x => x.classList.remove('open'));
    }
});

buildMenu('userMenu', 'userDD', 'All users', USERS);
buildMenu('actionMenu', 'actionDD', 'All actions', ACTIONS);

const q = new URLSearchParams(location.search);
if (q.get('user')) pick('userDD', q.get('user'), q.get('user'), document.querySelector(`#userMenu [data-val="${CSS.escape(q.get('user'))}"]`));
if (q.get('action')) pick('actionDD', q.get('action'), q.get('action'), document.querySelector(`#actionMenu [data-val="${CSS.escape(q.get('action'))}"]`));
if (q.get('startDate')) document.getElementById('startDate').value = q.get('startDate');
if (q.get('endDate')) document.getElementById('endDate').value = q.get('endDate');
renderTable();