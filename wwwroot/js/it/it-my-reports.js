document.addEventListener('DOMContentLoaded', function () {
  const lookupForm = document.getElementById('reportLookupForm');
  const trackingInput = document.getElementById('trackingLookup');
  const tbody = document.getElementById('myReportsBody');
  const filterTabs = document.querySelectorAll('.filter-tab');
  let currentFilter = 'All';

  function renderReports() {
    if (!tbody) return;

    const query = trackingInput ? (trackingInput.value || '').trim().toLowerCase() : '';
    let shown = 0;

    tbody.querySelectorAll('tr[data-group]').forEach(function (row) {
      const tracking = (row.getAttribute('data-tracking') || '').toLowerCase();
      const group = row.getAttribute('data-group');
      const matchesQuery = !query || tracking.includes(query);
      const matchesStatus =
        currentFilter === 'All' ||
        (currentFilter === 'Closed' && group === 'closed') ||
        (currentFilter === 'Open' && group === 'open');

      const match = matchesQuery && matchesStatus;
      row.hidden = !match;
      if (match) shown++;
    });

    const emptyRow = tbody.querySelector('[data-empty]');
    if (emptyRow) emptyRow.hidden = shown > 0;
  }

  filterTabs.forEach(function (btn) {
    btn.addEventListener('click', function () {
      currentFilter = btn.getAttribute('data-filter') || 'All';
      filterTabs.forEach(function (el) {
        el.classList.remove('active');
      });
      btn.classList.add('active');
      renderReports();
    });
  });

  if (lookupForm) {
    lookupForm.addEventListener('submit', function (e) {
      e.preventDefault();
      renderReports();
    });
  }

  if (trackingInput) {
    trackingInput.addEventListener('input', function () {
      if (!trackingInput.value.trim()) renderReports();
    });
  }

  renderReports();
});
