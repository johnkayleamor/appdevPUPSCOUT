const STATUS_TEXT = {
  none: "Not configured",
  green: "No open reports",
  yellow: "In progress",
  red: "Unresolved"
};

const ISSUE_PILL = {
  "Unresolved": "red",
  "In progress": "yellow",
  "Resolved": "green"
};

let currentFloor = null;

function esc(value) {
  return String(value ?? "").replace(/[&<>"']/g, c => ({
    "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
  }[c]));
}

function updateRoomCountBadges() {
  const label = `${FloorData.getMaxRooms()} rooms`;
  const toolbarBadge = document.getElementById("toolbar-room-count");
  const mapBadge = document.getElementById("map-room-pill");
  if (toolbarBadge) toolbarBadge.textContent = label;
  if (mapBadge) mapBadge.textContent = label;
}

function resetPanel() {
  const panel = document.getElementById("room-panel");
  if (!panel) return;
  panel.innerHTML = `
    <div class="details-kicker">ROOM DETAILS</div>
    <p class="details-empty">Select a room on the map to view its details.</p>
  `;
}

function renderIssue(i) {
  const ticketBaseUrl = document.getElementById("floorMapData")?.dataset.ticketUrl;
  let ticketUrl = "";
  if (ticketBaseUrl && Number.isInteger(Number(i.id))) {
    const url = new URL(ticketBaseUrl, window.location.origin);
    url.searchParams.set("id", i.id);
    ticketUrl = `<a href="${esc(url.href)}">View ticket</a>`;
  }
  return `
    <li class="issue">
      <details>
        <summary>
          <b>${esc(i.item)}</b> &mdash; ${esc(i.title)}
          <span class="pill ${ISSUE_PILL[i.status] ?? "green"}">${esc(i.status)}</span>
        </summary>
        <p class="issue-desc">${esc(i.description)}</p>
        <p class="issue-meta">${esc(i.category)} &middot; Reported ${esc(i.reportedAt)}</p>
        ${ticketUrl}
      </details>
    </li>`;
}

function getRoomReportUrl(floor, room) {
  const baseUrl = document.getElementById("floorMapData")?.dataset.reportUrl;
  const building = FloorData.getBuilding();
  if (!baseUrl || !building?.id || !room?.id) return "";

  const url = new URL(baseUrl, window.location.origin);
  url.searchParams.set("buildingId", building.id);
  url.searchParams.set("floorId", floor.id);
  url.searchParams.set("roomId", room.id);
  url.searchParams.set("source", "Map");
  return url.href;
}

function showRoomSummary(floor, svgRoomId) {
  const panel = document.getElementById("room-panel");
  if (!panel) return;

  const room = floor.rooms[svgRoomId];
  const roomName = room ? room.name : "Room " + svgRoomId.replace("room-", "");
  const headerHtml = `
    <div class="room-header-row">
      <h3 class="room-heading">${esc(roomName)}</h3>
    </div>`;

  if (!room) {
    panel.innerHTML = `
      <div class="details-kicker">ROOM DETAILS</div>
      ${headerHtml}
      <div class="status-badge-pill status-none">
        <i class="dot gray"></i>
        <span>${esc(STATUS_TEXT.none)}</span>
      </div>
      <hr class="details-divider" />
      <div class="setup-prompt">
        <div class="setup-title">Not configured</div>
        <p class="setup-copy">This room slot is not set up yet.</p>
      </div>`;
    return;
  }

  const status = FloorData.getRoomStatus(room);
  const pending = FloorData.getPendingIssues(room);
  const resolvedCount = FloorData.getResolvedCount(room);

  const groups = {};
  pending.forEach(i => (groups[FloorData.getTeam(i.category)] ??= []).push(i));
  const teamOrder = [...FloorData.getTeams(), "Unassigned"].filter(t => groups[t]);
  const teamsHtml = teamOrder.length
    ? teamOrder.map(team => `
        <h4 class="team-heading">${esc(team)} (${groups[team].length})</h4>
        <ul class="issue-list">${groups[team].map(renderIssue).join("")}</ul>`).join("")
    : `<p class="setup-copy">${FloorData.getOpenReportCount(room) > 0
      ? "Report details are limited to the assigned team and administrators."
      : "No pending reports."}</p>`;
  const reportUrl = getRoomReportUrl(floor, room);

  panel.innerHTML = `
    <div class="details-kicker">ROOM DETAILS</div>
    ${headerHtml}
    <div class="status-badge-pill status-${status}">
      <i class="dot ${status}"></i>
      <span>${esc(STATUS_TEXT[status] ?? STATUS_TEXT.green)}</span>
    </div>
    <hr class="details-divider" />
    <p class="pending-count"><b>Open reports:</b> ${FloorData.getOpenReportCount(room)}</p>
    ${teamsHtml}
    ${resolvedCount ? `<p class="resolved-note">Resolved: ${resolvedCount}</p>` : ""}
    ${reportUrl ? `<a class="btn-outline-crimson" href="${esc(reportUrl)}">Report an issue in this room</a>` : ""}`;
}

function applyRoomStatusClass(el, status) {
  el.classList.remove("room", "status-none", "status-gray", "status-green", "status-yellow", "status-red");
  el.classList.add("room", "status-" + status);
}

function getRoomDisplayLabel(floor, roomId) {
  const room = floor?.rooms?.[roomId];
  if (room && String(room.name || "").trim()) {
    return String(room.name).trim();
  }
  return roomId.replace("room-", "");
}

function syncRoomLabelVisual(floor, roomId) {
  const el = document.querySelector(`#map-container #${CSS.escape(roomId)}`);
  if (!el || !el.parentNode || typeof el.getBBox !== "function") return;

  const b = el.getBBox();
  const labelText = getRoomDisplayLabel(floor, roomId);
  let t = el.parentNode.querySelector(`text[data-room-label="${roomId}"]`);
  if (!t) {
    t = document.createElementNS("http://www.w3.org/2000/svg", "text");
    t.setAttribute("data-room-label", roomId);
    el.parentNode.appendChild(t);
  }

  const charCount = Math.max(1, labelText.length);
  const widthFit = (b.width * 0.72) / (charCount * 0.58);
  const heightFit = b.height * 0.55;
  const fontSize = Math.max(14, Math.min(80, widthFit, heightFit));

  t.setAttribute("x", b.x + b.width / 2);
  t.setAttribute("y", b.y + b.height / 2);
  t.setAttribute("dy", "0.35em");
  t.setAttribute("class", "room-label");
  t.style.fontSize = `${fontSize.toFixed(1)}px`;
  t.textContent = labelText;
}

function fitSvgToStage(container) {
  const svg = container.querySelector("svg");
  if (!svg) return;

  if (!svg.getAttribute("viewBox")) {
    const w = parseFloat(svg.getAttribute("width")) || 960;
    const h = parseFloat(svg.getAttribute("height")) || 600;
    svg.setAttribute("viewBox", `0 0 ${w} ${h}`);
  }

  svg.removeAttribute("width");
  svg.removeAttribute("height");
  svg.setAttribute("preserveAspectRatio", "xMidYMid meet");
}

function setupRooms(floor) {
  const validIds = new Set(FloorData.getAllRoomIds());
  document.querySelectorAll('#map-container [id^="room-"]').forEach(el => {
    if (!validIds.has(el.id)) return;

    const status = FloorData.getRoomStatus(floor.rooms[el.id]);
    applyRoomStatusClass(el, status);
    syncRoomLabelVisual(floor, el.id);

    if (!el.dataset.roomBound) {
      el.dataset.roomBound = "true";
      el.addEventListener("click", () => {
        document.querySelectorAll(".room.selected")
          .forEach(r => r.classList.remove("selected"));
        el.classList.add("selected");
        showRoomSummary(floor, el.id);
      });
    }
  });
}

async function renderMap(floor) {
  currentFloor = floor;
  const container = document.getElementById("map-container");
  if (!container) return;

  const template = FloorData.getTemplate(floor.templateId);
  container.innerHTML = `<p class="map-status-msg">Loading map...</p>`;

  try {
    const res = await fetch(template.map);
    if (!res.ok) throw new Error(res.status + " " + template.map);
    container.innerHTML = await res.text();
  } catch (err) {
    container.innerHTML = `<p class="map-status-msg">Unable to load map: ${esc(err.message)}.</p>`;
    return;
  }

  fitSvgToStage(container);
  setupRooms(floor);
  resetPanel();
}

function populateFloorSelect(selectedId) {
  const select = document.getElementById("floor-select");
  if (!select) return;

  select.innerHTML = FloorData.getFloors()
    .map(f => `<option value="${esc(f.id)}">${esc(f.name)}</option>`)
    .join("");

  if (selectedId != null) {
    select.value = String(selectedId);
  }
}

function switchToFloor(floor) {
  if (!floor) return;
  currentFloor = floor;

  const titleEl = document.getElementById("floor-title");
  if (titleEl) titleEl.textContent = floor.name;

  updateRoomCountBadges();
  populateFloorSelect(floor.id);
  renderMap(floor);
}

function setupFloorControls() {
  const floorSelect = document.getElementById("floor-select");
  if (floorSelect) {
    floorSelect.addEventListener("change", () => {
      const chosen = FloorData.getFloor(Number(floorSelect.value));
      if (chosen) switchToFloor(chosen);
    });
  }
}

document.addEventListener("DOMContentLoaded", () => {
  setupFloorControls();

  const floors = FloorData.getFloors();
  if (!floors.length) {
    const container = document.getElementById("map-container");
    if (container) container.innerHTML = `<p class="map-status-msg">No floor map is available yet.</p>`;
    return;
  }

  const initial = floors.find(f => f.id === FloorData.getSelectedFloorId()) || floors[0];
  switchToFloor(initial);
});
