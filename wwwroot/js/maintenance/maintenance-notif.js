const READ_STATUSES = ['Unread','Read'];
const NOTIF_TYPES = ['Assignment','StatusChange','Verification'];
const NOTIF_SAMPLES = [];

function buildMenu(menuId, ddId, defaultText, items) {
  const list = [{ val: '', label: defaultText }, ...items.map(v => ({ val: v, label: v }))];
  document.getElementById(menuId).innerHTML = list.map((it, i) =>
    `<button type="button" class="dd-item${i === 0 ? ' selected' : ''}" data-val="${it.val}" onclick="pick('${ddId}','${it.val}','${it.label}',this)">${it.label}</button>`
  ).join('');
}

function toggleDrawer() {
  document.getElementById('drawer').classList.toggle('open');
  document.getElementById('backdrop').classList.toggle('open');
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

function renderNotifs() {
  const st = document.getElementById('statusVal').value;
  const tp = document.getElementById('typeVal').value;
  const filtered = NOTIF_SAMPLES.filter(n => (!st || n.readStatus === st) && (!tp || n.type === tp));

  const tbody = document.getElementById('notifBody');
  if (filtered.length === 0) {
    tbody.innerHTML = `<tr><td colspan="6" class="empty-state">No notifications found for the selected filter.</td></tr>`;
  } else {
    tbody.innerHTML = filtered.map(n => `
      <tr>
        <td><span class="tag">${n.type}</span></td>
        <td>${n.message}</td>
        <td class="col-code">${n.ticketCode}</td>
        <td><span class="tag">${n.readStatus}</span></td>
        <td class="col-date">${n.created}</td>
        <td class="col-center"><a href="#" class="view-btn">Open</a></td>
      </tr>`).join('');
  }
  document.getElementById('countBadge').innerHTML = `Showing <strong>${filtered.length}</strong> ${filtered.length === 1 ? 'notification' : 'notifications'}`;
}

function applyFilters(e) {
  e.preventDefault();
  renderNotifs();
  const url = new URL(location.href);
  [['readStatus','statusVal'],['type','typeVal']].forEach(([k,id]) => {
    const v = document.getElementById(id).value;
    v ? url.searchParams.set(k, v) : url.searchParams.delete(k);
  });
  history.replaceState({}, '', url);
}

function resetFilters() {
  pick('statusDD', '', 'All notifications', document.querySelector('#statusMenu .dd-item'));
  pick('typeDD', '', 'All types', document.querySelector('#typeMenu .dd-item'));
  const url = new URL(location.href);
  ['readStatus','type'].forEach(k => url.searchParams.delete(k));
  history.replaceState({}, '', url);
  renderNotifs();
}

document.addEventListener('click', e => {
  if (!e.target.closest('.select-field')) document.querySelectorAll('.select-field.open').forEach(x => x.classList.remove('open'));
});

buildMenu('statusMenu', 'statusDD', 'All notifications', READ_STATUSES);
buildMenu('typeMenu', 'typeDD', 'All types', NOTIF_TYPES);

const q = new URLSearchParams(location.search);
if (q.get('readStatus')) pick('statusDD', q.get('readStatus'), q.get('readStatus'), document.querySelector(`#statusMenu [data-val="${CSS.escape(q.get('readStatus'))}"]`));
if (q.get('type')) pick('typeDD', q.get('type'), q.get('type'), document.querySelector(`#typeMenu [data-val="${CSS.escape(q.get('type'))}"]`));
renderNotifs();