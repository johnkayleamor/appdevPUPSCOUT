document.addEventListener('DOMContentLoaded', function () {
  const MY_REPORTS = [];
  let currentFilter = 'All';

  const lookupForm = document.getElementById('reportLookupForm');
  const trackingInput = document.getElementById('trackingLookup');
  const tbody = document.getElementById('myReportsBody');
  const filterTabs = document.querySelectorAll('.filter-tab');

  function renderReports() {
    if (!tbody) return;
    const query = trackingInput ? (trackingInput.value || '').trim().toLowerCase() : '';

    const filtered = MY_REPORTS.filter(function (item) {
      const matchesQuery = !query || (item.tracking || '').toLowerCase().includes(query);
      const st = (item.status || '').toLowerCase();
      const matchesStatus =
        currentFilter === 'All' ||
        (currentFilter === 'Closed' && st === 'closed') ||
        (currentFilter === 'Open' && st !== 'closed');
      return matchesQuery && matchesStatus;
    });

    if (filtered.length === 0) {
      tbody.innerHTML = '<tr class="empty-row"><td colspan="6">No reports submitted yet.</td></tr>';
      return;
    }

    tbody.innerHTML = filtered.map(function (r) {
      return '<tr>' +
        '<td><a href="it-ticket-details.html?tracking=' + encodeURIComponent(r.tracking || '') + '">' + (r.tracking || '') + '</a></td>' +
        '<td>' + (r.category || '') + '</td>' +
        '<td>' + (r.location || '') + '</td>' +
        '<td>' + (r.equipment || '') + '</td>' +
        '<td>' + (r.status || '') + '</td>' +
        '<td>' + (r.created || '') + '</td>' +
      '</tr>';
    }).join('');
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

  renderReports();
});
