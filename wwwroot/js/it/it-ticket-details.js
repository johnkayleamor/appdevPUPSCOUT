document.addEventListener('DOMContentLoaded', function () {
  const params = new URLSearchParams(window.location.search);
  const tracking = params.get('tracking');
  const headTracking = document.getElementById('headTracking');
  const fieldTracking = document.getElementById('fieldTracking');

  if (tracking) {
    if (headTracking) headTracking.textContent = 'Tracking: ' + tracking;
    if (fieldTracking) fieldTracking.textContent = tracking;
  }
});