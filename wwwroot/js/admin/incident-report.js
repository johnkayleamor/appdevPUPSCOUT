document.addEventListener('DOMContentLoaded', function () {
  const URGENCY_OPTIONS = [
    {
      val: 'Low',
      label: 'Low - minor or cosmetic; no class or work impact'
    },
    {
      val: 'Medium',
      label: 'Medium - noticeable issue, but class or work can continue'
    },
    {
      val: 'High',
      label: 'High - safety hazard, or stops a class or work'
    }
  ];
  const BUILDINGS = ['South Wing Main'];
  const FLOORS = ['1', '2', '3', '4', '5', '6'];
  const ROOMS = [
    '1', '2', '3', '4', '5', '6',
    '7', '8', '9', '10', '11', '12',
    '13', '14', '15', '16', '17', '18'
  ];
  const EQUIPMENT_ITEMS = [
    'Computer',
    'Projector',
    'Printer',
    'Monitor',
    'Lighting',
    'Electrical Outlet',
    'Chairs and Tables',
    'Doors and Windows',
    'Ceiling',
    'Plumbing',
    'Other'
  ];

  const categoryVal = document.getElementById('categoryVal');
  const equipmentVal = document.getElementById('equipmentVal');
  const chipsContainer = document.getElementById('equipmentChips');
  const form = document.getElementById('submitReportForm');

  document.querySelectorAll('.cat-option').forEach(function (btn) {
    btn.addEventListener('click', function () {
      const cat = btn.getAttribute('data-cat') || 'Hardware';
      if (categoryVal) categoryVal.value = cat;
      document.querySelectorAll('.cat-option').forEach(function (el) {
        el.classList.remove('active');
      });
      btn.classList.add('active');
    });
  });

  function pickChip(val, btn) {
    if (equipmentVal) equipmentVal.value = val;
    if (chipsContainer) {
      chipsContainer.querySelectorAll('.chip-btn').forEach(function (el) {
        el.classList.remove('active');
      });
    }
    if (btn) btn.classList.add('active');
  }

  function buildChips() {
    if (!chipsContainer) return;
    const currentVal = equipmentVal ? equipmentVal.value : '';
    chipsContainer.innerHTML = '';

    EQUIPMENT_ITEMS.forEach(function (item) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'chip-btn' + (item === currentVal ? ' active' : '');
      btn.textContent = item;
      btn.addEventListener('click', function () {
        pickChip(item, btn);
      });
      chipsContainer.appendChild(btn);
    });
  }

  function closeAllDropdowns() {
    document.querySelectorAll('.select-field.open').forEach(function (box) {
      box.classList.remove('open');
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

  function buildDropdown(menuId, ddId, triggerId, defaultLabel, items, selectedVal) {
    const menu = document.getElementById(menuId);
    const box = document.getElementById(ddId);
    const trigger = document.getElementById(triggerId);
    if (!menu || !box) return;

    if (trigger) {
      trigger.addEventListener('click', function (e) {
        e.stopPropagation();
        const isOpen = box.classList.contains('open');
        closeAllDropdowns();
        if (!isOpen) box.classList.add('open');
      });
    }

    const list = [{ val: '', label: defaultLabel }].concat(
      items.map(function (item) {
        return typeof item === 'string' ? { val: item, label: item } : item;
      })
    );

    menu.innerHTML = '';
    list.forEach(function (item, idx) {
      const isSelected = selectedVal != null ? item.val === selectedVal : idx === 0;
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'dd-item' + (isSelected ? ' selected' : '');
      btn.textContent = item.label;
      btn.addEventListener('click', function () {
        pickOption(ddId, item.val, item.label, btn);
      });
      menu.appendChild(btn);
    });
  }

  document.addEventListener('click', function (e) {
    if (!e.target.closest('.select-field')) {
      closeAllDropdowns();
    }
  });

  if (form) {
    form.addEventListener('submit', function (e) {
      if (!form.getAttribute('action')) {
        e.preventDefault();
      }
    });
  }

  buildDropdown('urgencyMenu', 'urgencyDD', 'urgencyTrigger', 'Select urgency', URGENCY_OPTIONS, 'Medium');
  buildDropdown('buildingMenu', 'buildingDD', 'buildingTrigger', 'Select building', BUILDINGS);
  buildDropdown('floorMenu', 'floorDD', 'floorTrigger', 'Select floor', FLOORS);
  buildDropdown('roomMenu', 'roomDD', 'roomTrigger', 'Select room', ROOMS);
  buildChips();
});