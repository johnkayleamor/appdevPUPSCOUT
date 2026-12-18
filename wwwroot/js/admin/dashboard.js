document.addEventListener("DOMContentLoaded", function () {
  const donut = document.querySelector("[data-status-donut]");
  if (!donut) return;

  const segments = [
    ["pending", "#B45309"],
    ["assigned", "#0369A1"],
    ["inProgress", "#C2410C"],
    ["pendingVerification", "#6D28D9"],
    ["closed", "#15803D"],
    ["invalidSpam", "#7A0000"]
  ].map(function ([key, color]) {
    const attribute = key.replace(/[A-Z]/g, function (letter) {
      return "-" + letter.toLowerCase();
    });
    return { count: Number(donut.dataset[attribute]) || 0, color: color };
  });

  const total = segments.reduce(function (sum, segment) {
    return sum + segment.count;
  }, 0);
  if (total === 0) return;

  let position = 0;
  const gradient = segments.map(function (segment) {
    const start = position;
    position += segment.count / total * 100;
    return segment.color + " " + start + "% " + position + "%";
  });

  donut.style.background = "conic-gradient(" + gradient.join(", ") + ")";
});