const params = new URLSearchParams(window.location.search);
const tracking = params.get('tracking');
if (tracking) {
    document.getElementById('headTracking').textContent = 'Tracking: ' + tracking;
    document.getElementById('fieldTracking').textContent = tracking;
}