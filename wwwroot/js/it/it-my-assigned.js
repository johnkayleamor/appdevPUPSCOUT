document.addEventListener('DOMContentLoaded', function () {
  const STATUS_OPTIONS = [
    'Pending',
    'Assigned',
    'InProgress',
    'PendingVerification',
    'Closed',
    'InvalidSpam'
  ];
  const PRIORITY_OPTIONS = ['Low', 'Medium', 'High', 'Critical'];

  const filterForm = document.getElementById('assignedFilterForm');
  const resetBtn = document.getElementById('resetFiltersBtn');
  const statusVal = document.getElementById('statusVal');
  const priorityVal = document.getElementById('priorityVal');
  const tbody = document.getElementById('assignedTicketsBody');

  function buildDropdown(menuId, ddId, defaultLabel, items) {
    const menu = document.getElementById(menuId);
    if (!menu) return;

    const list = [{ val: '', label: defaultLabel }].concat(
      items.map(function (v) {
        return { val: v, label: v };
      })
    );

    menu.innerHTML = '';
    list.forEach(function (item, idx) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'dd-item' + (idx === 0 ? ' selected' : '');
      btn.textContent = item.label;
      btn.addEventListener('click', function () {
        pickOption(ddId, item.val, item.label, btn);
      });
      menu.appendChild(btn);
    });
  }

  function closeAllDropdowns() {
    document.querySelectorAll('.select-field.open').forEach(function (box) {
      box.classList.remove('open');
    });
  }

  function setupDropdownToggle(ddId, triggerId) {
    const box = document.getElementById(ddId);
    const trigger = document.getElementById(triggerId);
    if (!box || !trigger) return;

    trigger.addEventListener('click', function (e) {
      e.stopPropagation();
      const isOpen = box.classList.contains('open');
      closeAllDropdowns();
      if (!isOpen) box.classList.add('open');
    });
  }

  function pickOption(ddId, val, label, btn) {
    const box = document.getElementById(ddId);
    if (!box) return;

    const hidden = box.querySelector('input[type="hidden"]');
    const labelEl = box.querySelector('.dd-label');
    if (hidden) hidden.value = val;
    if (labelEl) labelEl.textContent = label;

    box.querySelectorAll('.dd-item').forEach(function (b) {
      b.classList.remove('selected');
    });
    if (btn) btn.classList.add('selected');
    box.classList.remove('open');
  }

  function renderTickets() {
    if (!tbody) return;

    const statusFilter = statusVal ? statusVal.value : '';
    const priorityFilter = priorityVal ? priorityVal.value : '';
    let shown = 0;

    tbody.querySelectorAll('tr[data-status]').forEach(function (row) {
      const matchStatus = !statusFilter || row.getAttribute('data-status') === statusFilter;
      const matchPriority = !priorityFilter || row.getAttribute('data-priority') === priorityFilter;
      const match = matchStatus && matchPriority;
      row.hidden = !match;
      if (match) shown++;
    });

    const emptyRow = tbody.querySelector('[data-empty]');
    if (emptyRow) emptyRow.hidden = shown > 0;
  }

  if (filterForm) {
    filterForm.addEventListener('submit', function (e) {
      e.preventDefault();
      renderTickets();
    });
  }

  if (resetBtn) {
    resetBtn.addEventListener('click', function () {
      pickOption('statusDD', '', 'All statuses', document.querySelector('#statusMenu .dd-item'));
      pickOption('priorityDD', '', 'All priorities', document.querySelector('#priorityMenu .dd-item'));
      renderTickets();
    });
  }

  document.addEventListener('click', function (e) {
    if (!e.target.closest('.select-field')) {
      closeAllDropdowns();
    }
  });

  setupDropdownToggle('statusDD', 'statusTrigger');
  setupDropdownToggle('priorityDD', 'priorityTrigger');
  buildDropdown('statusMenu', 'statusDD', 'All statuses', STATUS_OPTIONS);
  buildDropdown('priorityMenu', 'priorityDD', 'All priorities', PRIORITY_OPTIONS);
  renderTickets();
});
