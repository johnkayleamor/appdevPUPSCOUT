document.addEventListener('DOMContentLoaded', function () {
  const URGENCY_OPTIONS = [
    {
      value: 'Low',
      label: 'Low - minor or cosmetic; no class or work impact'
    },
    {
      value: 'Medium',
      label: 'Medium - noticeable issue, but class or work can continue'
    },
    {
      value: 'High',
      label: 'High - safety hazard, or stops a class or work'
    }
  ];

  const form = document.getElementById('submitReportForm');
  if (!form) return;

  const urls = {
    buildings: form.dataset.buildingsUrl,
    floors: form.dataset.floorsUrl,
    rooms: form.dataset.roomsUrl,
    equipment: form.dataset.equipmentUrl
  };

  const categoryVal = document.getElementById('categoryVal');
  const urgencyVal = document.getElementById('urgencyVal');
  const urgencyReasonGroup = document.getElementById('urgencyReasonGroup');
  const urgencyReasonInput = document.getElementById('urgencyReason');
  const buildingVal = document.getElementById('buildingVal');
  const floorVal = document.getElementById('floorVal');
  const roomVal = document.getElementById('roomVal');
  const equipmentVal = document.getElementById('equipmentVal');
  const isOtherVal = document.getElementById('isOtherEquipmentVal');
  const equipmentChips = document.getElementById('equipmentChips');
  const equipmentHint = document.getElementById('equipmentHint');
  const otherEquipmentGroup = document.getElementById('otherEquipmentGroup');
  const otherEquipmentName = document.getElementById('otherEquipmentName');
  const descriptionBox = document.getElementById('descriptionBox');
  const messageEl = document.getElementById('reportFormMessage');
  const submitBtn = document.getElementById('submitReportBtn');

  const dropdowns = {};

  function closeAllDropdowns() {
    document.querySelectorAll('.select-field.open').forEach(function (box) {
      box.classList.remove('open');
    });
  }

  function createDropdown(key, boxId, triggerId, menuId, hiddenEl, defaultLabel, onChange) {
    const box = document.getElementById(boxId);
    const trigger = document.getElementById(triggerId);
    const menu = document.getElementById(menuId);
    if (!box || !trigger || !menu || !hiddenEl) return null;

    const labelEl = trigger.querySelector('.dd-label');
    if (!labelEl) return null;

    let items = [];
    let changeHandler = onChange || null;

    function render() {
      menu.innerHTML = '';
      const options = [{ value: '', label: defaultLabel }].concat(items);
      let foundSelected = false;

      options.forEach(function (item) {
        const value = item.value === null || item.value === undefined ? '' : String(item.value);
        const isSelected = value !== '' && value === hiddenEl.value;
        if (isSelected) foundSelected = true;

        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'dd-item' + (isSelected ? ' selected' : '');
        btn.textContent = item.label;
        btn.addEventListener('click', function (e) {
          e.stopPropagation();
          select(value, item.label);
          close();
        });
        menu.appendChild(btn);
      });

      if (!foundSelected && hiddenEl.value === '') {
        labelEl.textContent = defaultLabel;
      }
    }

    function close() {
      box.classList.remove('open');
    }

    function select(value, label) {
      const next = value === null || value === undefined ? '' : String(value);
      const changed = hiddenEl.value !== next;
      hiddenEl.value = next;
      labelEl.textContent = label || defaultLabel;
      render();
      if (changed && changeHandler) return changeHandler(next);
      return Promise.resolve();
    }

    function reset() {
      hiddenEl.value = '';
      labelEl.textContent = defaultLabel;
      render();
    }

    function setItems(list) {
      items = Array.isArray(list) ? list : [];
      render();
    }

    trigger.addEventListener('click', function (e) {
      e.stopPropagation();
      const wasOpen = box.classList.contains('open');
      closeAllDropdowns();
      if (!wasOpen) {
        render();
        box.classList.add('open');
      }
    });

    const api = {
      setItems: setItems,
      reset: reset,
      select: select,
      getItems: function () { return items; },
      setOnChange: function (handler) {
        changeHandler = handler;
      }
    };
    dropdowns[key] = api;
    return api;
  }

  const urgencyDropdown = createDropdown(
    'urgency', 'urgencyDD', 'urgencyTrigger', 'urgencyMenu', urgencyVal,
    'Select urgency', function () { syncUrgencyReason(); });
  const buildingDropdown = createDropdown(
    'building', 'buildingDD', 'buildingTrigger', 'buildingMenu', buildingVal, 'Select building');
  const floorDropdown = createDropdown(
    'floor', 'floorDD', 'floorTrigger', 'floorMenu', floorVal, 'Select floor');
  const roomDropdown = createDropdown(
    'room', 'roomDD', 'roomTrigger', 'roomMenu', roomVal, 'Select room');

  function showError(message) {
    if (!messageEl) return;
    messageEl.textContent = message;
    messageEl.classList.remove('is-hidden');
    if (messageEl.scrollIntoView) {
      messageEl.scrollIntoView({ block: 'nearest' });
    }
  }

  function clearMessage() {
    if (!messageEl) return;
    messageEl.textContent = '';
    messageEl.classList.add('is-hidden');
  }

  function getJson(url, params) {
    if (!url) return Promise.reject(new Error('Missing endpoint'));
    const query = params ? new URLSearchParams(params).toString() : '';
    const target = query ? url + '?' + query : url;
    return fetch(target, {
      headers: { 'Accept': 'application/json' },
      credentials: 'same-origin'
    }).then(function (response) {
      if (!response.ok) throw new Error('Request failed');
      return response.json();
    });
  }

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

  function syncUrgencyReason() {
    const isHigh = urgencyVal && urgencyVal.value === 'High';
    if (urgencyReasonGroup) urgencyReasonGroup.classList.toggle('is-hidden', !isHigh);
    if (urgencyReasonInput) {
      urgencyReasonInput.required = isHigh;
      if (!isHigh) urgencyReasonInput.value = '';
    }
  }

  if (urgencyDropdown) {
    urgencyDropdown.setItems(URGENCY_OPTIONS);
    syncUrgencyReason();
  }

  function setOtherMode(isOther) {
    if (isOtherVal) isOtherVal.value = isOther ? 'true' : 'false';
    if (otherEquipmentGroup) otherEquipmentGroup.classList.toggle('is-hidden', !isOther);
    if (otherEquipmentName) {
      otherEquipmentName.required = isOther;
      if (!isOther) otherEquipmentName.value = '';
    }
  }

  function markActiveChip(activeBtn) {
    if (!equipmentChips) return;
    equipmentChips.querySelectorAll('.chip-btn').forEach(function (el) {
      el.classList.remove('active');
    });
    if (activeBtn) activeBtn.classList.add('active');
  }

  let equipmentItems = [];

  function buildEquipmentChips() {
    if (!equipmentChips) return;
    equipmentChips.innerHTML = '';

    equipmentItems.forEach(function (item) {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'chip-btn';
      btn.textContent = item.name;
      btn.addEventListener('click', function () {
        if (equipmentVal) equipmentVal.value = String(item.id);
        setOtherMode(false);
        markActiveChip(btn);
      });
      equipmentChips.appendChild(btn);
    });

    const otherBtn = document.createElement('button');
    otherBtn.type = 'button';
    otherBtn.className = 'chip-btn';
    otherBtn.textContent = 'Other';
    otherBtn.addEventListener('click', function () {
      if (equipmentVal) equipmentVal.value = '';
      setOtherMode(true);
      markActiveChip(otherBtn);
      if (otherEquipmentName) otherEquipmentName.focus();
    });
    equipmentChips.appendChild(otherBtn);
  }

  function clearEquipment(hint) {
    equipmentItems = [];
    if (equipmentVal) equipmentVal.value = '';
    setOtherMode(false);
    if (equipmentChips) equipmentChips.innerHTML = '';
    if (equipmentHint) {
      equipmentHint.textContent = hint || '';
      equipmentHint.classList.toggle('is-hidden', !hint);
    }
  }

  function loadEquipment(roomId) {
    clearEquipment('');
    if (!roomId) {
      clearEquipment('Select a building, floor, and room to see equipment.');
      return Promise.resolve();
    }

    if (equipmentHint) {
      equipmentHint.textContent = 'Loading equipment...';
      equipmentHint.classList.remove('is-hidden');
    }

    return getJson(urls.equipment, { roomId: roomId })
      .then(function (data) {
        if (!roomVal || roomVal.value !== roomId) return;
        equipmentItems = Array.isArray(data) ? data : [];
        if (equipmentHint) {
          equipmentHint.textContent = equipmentItems.length > 0
            ? ''
            : 'No listed equipment for this room. Choose Other to name it.';
          equipmentHint.classList.toggle('is-hidden', !equipmentHint.textContent);
        }
        buildEquipmentChips();
      })
      .catch(function () {
        if (!roomVal || roomVal.value !== roomId) return;
        const message = 'Unable to load equipment. Refresh the page and try again.';
        clearEquipment(message);
        showError(message);
      });
  }

  if (buildingDropdown) {
    buildingDropdown.setOnChange(function (value) {
      if (floorDropdown) {
        floorDropdown.reset();
        floorDropdown.setItems([]);
      }
      if (roomDropdown) {
        roomDropdown.reset();
        roomDropdown.setItems([]);
      }
      clearEquipment('');

      if (!value) {
        clearEquipment('Select a building, floor, and room to see equipment.');
        return;
      }

      return getJson(urls.floors, { buildingId: value })
        .then(function (data) {
          if (!buildingVal || buildingVal.value !== value) return;
          if (floorDropdown) {
            floorDropdown.setItems((Array.isArray(data) ? data : []).map(function (floor) {
              return { value: String(floor.id), label: floor.name };
            }));
          }
        })
        .catch(function () {
          if (!buildingVal || buildingVal.value !== value) return;
          showError('Unable to load floors. Refresh the page and try again.');
        });
    });
  }

  if (floorDropdown) {
    floorDropdown.setOnChange(function (value) {
      if (roomDropdown) {
        roomDropdown.reset();
        roomDropdown.setItems([]);
      }
      clearEquipment('');

      if (!value) {
        clearEquipment('Select a building, floor, and room to see equipment.');
        return;
      }

      return getJson(urls.rooms, { floorId: value })
        .then(function (data) {
          if (!floorVal || floorVal.value !== value) return;
          const rooms = (Array.isArray(data) ? data : []).filter(function (room) {
            return room.isActive !== false;
          });
          if (roomDropdown) {
            roomDropdown.setItems(rooms.map(function (room) {
              return { value: String(room.id), label: room.name };
            }));
          }
        })
        .catch(function () {
          if (!floorVal || floorVal.value !== value) return;
          showError('Unable to load rooms. Refresh the page and try again.');
        });
    });
  }

  if (roomDropdown) {
    roomDropdown.setOnChange(function (value) {
      return loadEquipment(value);
    });
  }

  document.addEventListener('click', function (e) {
    if (!e.target.closest('.select-field')) {
      closeAllDropdowns();
    }
  });

  document.addEventListener('keydown', function (e) {
    if (e.key === 'Escape') closeAllDropdowns();
  });

  function loadBuildings() {
    if (!buildingDropdown) return Promise.resolve();
    return getJson(urls.buildings)
      .then(function (data) {
        buildingDropdown.setItems((Array.isArray(data) ? data : []).map(function (building) {
          return { value: String(building.id), label: building.name };
        }));
      })
      .catch(function () {
        showError('Unable to load buildings. Refresh the page and try again.');
      });
  }

  function selectInitialValue(dropdown, value) {
    if (!dropdown || !value) return Promise.resolve();
    const option = dropdown.getItems().find(function (item) {
      return String(item.value) === String(value);
    });
    return option ? dropdown.select(option.value, option.label) : Promise.resolve();
  }

  setOtherMode(false);
  syncUrgencyReason();
  loadBuildings().then(function () {
    return selectInitialValue(buildingDropdown, form.dataset.initialBuildingId);
  }).then(function () {
    return selectInitialValue(floorDropdown, form.dataset.initialFloorId);
  }).then(function () {
    return selectInitialValue(roomDropdown, form.dataset.initialRoomId);
  }).catch(function () {
    showError('Unable to load the selected location. Choose the building, floor, and room again.');
  });

  form.addEventListener('submit', function (e) {
    clearMessage();

    function fail(message) {
      e.preventDefault();
      showError(message);
    }

    if (!categoryVal || (categoryVal.value !== 'Hardware' && categoryVal.value !== 'Facility')) {
      fail('Select a category.');
      return;
    }

    if (!buildingVal || !buildingVal.value) {
      fail('Select a building.');
      return;
    }

    if (!floorVal || !floorVal.value) {
      fail('Select a floor.');
      return;
    }

    if (!roomVal || !roomVal.value) {
      fail('Select a room.');
      return;
    }

    const isOther = isOtherVal && isOtherVal.value === 'true';
    if (isOther) {
      const otherName = otherEquipmentName ? otherEquipmentName.value.trim() : '';
      if (otherName.length < 3 || otherName.length > 60) {
        fail('Enter an Other equipment name of 3 to 60 characters.');
        return;
      }
      if (/[<>]/.test(otherName)) {
        fail('Equipment name cannot contain angle brackets.');
        return;
      }
      otherEquipmentName.value = otherName;
    } else if (!equipmentVal || !equipmentVal.value) {
      fail('Select equipment or choose Other (specify).');
      return;
    }

    const urgency = urgencyVal ? urgencyVal.value : '';
    if (urgency !== 'Low' && urgency !== 'Medium' && urgency !== 'High') {
      fail('Select an urgency level.');
      return;
    }

    if (urgency === 'High') {
      const reason = urgencyReasonInput ? urgencyReasonInput.value.trim() : '';
      if (reason.length < 10 || reason.length > 200) {
        fail('High urgency requires a reason of 10 to 200 characters.');
        return;
      }
      if (/[<>]/.test(reason)) {
        fail('High urgency reason cannot contain angle brackets.');
        return;
      }
      urgencyReasonInput.value = reason;
    } else if (urgencyReasonInput) {
      urgencyReasonInput.value = '';
    }

    const description = descriptionBox ? descriptionBox.value.trim() : '';
    if (description.length < 10 || description.length > 2000) {
      fail('Description must be 10 to 2000 characters.');
      return;
    }
    if (descriptionBox) descriptionBox.value = description;

    if (submitBtn) {
      submitBtn.disabled = true;
      submitBtn.textContent = 'Submitting...';
    }
  });

  window.addEventListener('pageshow', function () {
    if (submitBtn) {
      submitBtn.disabled = false;
      submitBtn.textContent = 'Submit Report';
    }
  });
});
