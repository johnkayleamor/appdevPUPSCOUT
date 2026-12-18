function applyRange(e) {
    e.preventDefault();
    const f = document.getElementById('fromDate').value;
    const t = document.getElementById('toDate').value;
    const url = new URL(location.href);
    f ? url.searchParams.set('from', f) : url.searchParams.delete('from');
    t ? url.searchParams.set('to', t) : url.searchParams.delete('to');
    history.replaceState({}, '', url);
}

function resetRange() {
    document.getElementById('fromDate').value = '';
    document.getElementById('toDate').value = '';
    const url = new URL(location.href);
    ['from', 'to'].forEach(k => url.searchParams.delete(k));
    history.replaceState({}, '', url);
}

// Razor merge: bind Hardware & Facility values from Model.ByCategory
new Chart(document.getElementById('catChart'), {
    type: 'bar',
    data: {
        labels: ['Hardware', 'Facility'],
        datasets: [{
            label: 'Avg completion hours',
            data: [0, 0],
            backgroundColor: 'rgba(22, 163, 74, 0.78)',
            borderColor: '#15803D',
            borderWidth: 1,
            borderRadius: 6,
            maxBarThickness: 70
        }]
    },
    options: {
        responsive: true,
        maintainAspectRatio: false,
        plugins: { legend: { labels: { font: { size: 11 } } } },
        scales: {
            y: { beginAtZero: true, suggestedMax: 1, grid: { color: '#E2E8F0' }, ticks: { font: { size: 10 } } },
            x: { grid: { display: false }, ticks: { font: { size: 11 } } }
        }
    }
});

// Razor merge: replace sourceLabels & sourceValues with Model.ReportSources
const sourceLabels = [];
const sourceValues = [];
const hasSource = sourceValues.reduce((a, b) => a + b, 0) > 0;

new Chart(document.getElementById('sourceChart'), {
    type: 'doughnut',
    data: {
        labels: hasSource ? sourceLabels : ['No records yet'],
        datasets: [{
            data: hasSource ? sourceValues : [1],
            backgroundColor: hasSource ? ['#DC2626', '#991B1B', '#F87171'] : ['#E2E8F0'],
            borderWidth: 2,
            borderColor: '#FFFFFF'
        }]
    },
    options: {
        responsive: true,
        maintainAspectRatio: false,
        cutout: '56%',
        plugins: {
            tooltip: { enabled: hasSource },
            legend: { position: 'bottom', labels: { font: { size: 10.5 }, boxWidth: 11 } }
        }
    }
});