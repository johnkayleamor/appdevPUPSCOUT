document.addEventListener('DOMContentLoaded', function () {
  const ddBox = document.getElementById('availabilityDD');
  const trigger = document.getElementById('availabilityTrigger');
  const menu = document.getElementById('availabilityMenu');
  const hiddenInput = document.getElementById('availabilityVal');
  const currentEl = document.getElementById('currentAvailabilityText');
  const feedback = document.getElementById('availabilityFeedback');
  const form = document.getElementById('availabilityForm');

  if (trigger && ddBox) {
    trigger.addEventListener('click', function (e) {
      e.stopPropagation();
      const isOpen = ddBox.classList.contains('open');
      document.querySelectorAll('.select-field.open').forEach(function (box) {
        box.classList.remove('open');
      });
      if (!isOpen) ddBox.classList.add('open');
    });
  }

  if (menu && ddBox) {
    menu.querySelectorAll('.dd-item').forEach(function (btn) {
      btn.addEventListener('click', function () {
        const val = btn.getAttribute('data-value') || '';
        const labelEl = ddBox.querySelector('.dd-label');

        if (hiddenInput) hiddenInput.value = val;
        if (labelEl) {
          labelEl.textContent = val;
          labelEl.classList.remove('dd-placeholder');
        }

        menu.querySelectorAll('.dd-item').forEach(function (item) {
          item.classList.remove('selected');
        });
        btn.classList.add('selected');
        ddBox.classList.remove('open');

        if (feedback) feedback.textContent = '';
      });
    });
  }

  document.addEventListener('click', function (e) {
    if (!e.target.closest('.select-field')) {
      document.querySelectorAll('.select-field.open').forEach(function (box) {
        box.classList.remove('open');
      });
    }
  });

  if (form) {
    form.addEventListener('submit', function (e) {
      e.preventDefault();
      const selected = hiddenInput ? hiddenInput.value : '';

      if (!selected) {
        if (feedback) feedback.textContent = 'Pumili muna ng availability sa dropdown.';
        return;
      }

      if (currentEl) {
        currentEl.textContent = selected;
        currentEl.classList.add('has-value');
      }

      if (feedback) {
        feedback.textContent = 'Availability updated to ' + selected + '.';
      }
    });
  }
});
