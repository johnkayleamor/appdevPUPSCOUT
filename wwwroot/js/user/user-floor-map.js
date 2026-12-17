const STATUS_TEXT = {
    none: "No open reports",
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
let selectedRoomId = null;

function esc(value) {
    return String(value ?? "").replace(/[&<>"']/g, c => ({
        "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
    }[c]));
}

function updateRoomCountBadges() {
    const maxRooms = FloorData.getMaxRooms();
    const label = `${maxRooms} rooms`;
    const toolbarBadge = document.getElementById("toolbar-room-count");
    const mapBadge = document.getElementById("map-room-pill");
    if (toolbarBadge) toolbarBadge.textContent = label;
    if (mapBadge) mapBadge.textContent = label;
}

function resetPanel() {
    selectedRoomId = null;
    const panel = document.getElementById("room-panel");
    if (!panel) return;
    panel.innerHTML = `
        <div class="details-kicker">ROOM DETAILS</div>
        <p class="details-empty">Select a room on the map to view its details.</p>
    `;
}

function renderUserIssue(issue) {
    return `
        <li class="issue">
            <details>
                <summary>
                    <b>${esc(issue.item)}</b> – ${esc(issue.title)}
                    <span class="pill ${ISSUE_PILL[issue.status] ?? "green"}">${esc(issue.status)}</span>
                </summary>
                <p class="issue-desc">${esc(issue.description)}</p>
                <p class="issue-meta">Reported ${esc(issue.reportedAt)}</p>
            </details>
        </li>`;
}

function showRoomSummary(floor, svgRoomId) {
    selectedRoomId = svgRoomId;
    const panel = document.getElementById("room-panel");
    if (!panel) return;

    const room = floor.rooms?.[svgRoomId];
    const roomName = room?.name?.trim() || ("Room " + svgRoomId.replace("room-", ""));
    const status = room ? FloorData.getRoomStatus(room) : "none";
    const badgeClass = status === "none" ? "green" : status;
    const statusLabel = STATUS_TEXT[status] ?? "No open reports";

    const issues = room?.issues || [];
    const pending = FloorData.getPendingIssues(room);
    const resolvedCount = issues.length - pending.length;

    const issuesHtml = issues.length
        ? `<ul class="issue-list">${issues.map(renderUserIssue).join("")}</ul>`
        : `<p class="setup-copy">No reports submitted for this room.</p>`;

    panel.innerHTML = `
        <div class="details-kicker">ROOM DETAILS</div>
        <div class="room-header-row">
            <h3 class="room-heading">${esc(roomName)}</h3>
        </div>
        <div class="status-badge-pill status-${badgeClass}">
            <i class="dot ${badgeClass}"></i>
            <span>${esc(statusLabel)}</span>
        </div>
        <hr class="details-divider" />
        <p class="pending-count"><b>Open reports:</b> ${pending.length}</p>
        ${issuesHtml}
        ${resolvedCount ? `<p class="resolved-note">Resolved: ${resolvedCount}</p>` : ""}`;
}

function applyRoomStatusClass(el, status) {
    const visualStatus = status === "none" ? "green" : status;
    el.classList.remove("room", "status-none", "status-gray", "status-green", "status-yellow", "status-red");
    el.classList.add("room", "status-" + visualStatus);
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
    if (!el || !el.parentNode) return;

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
    const fontSize = Math.max(40, Math.min(80, widthFit, heightFit));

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
        const status = FloorData.getRoomStatus(floor.rooms?.[el.id]);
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
    const template = FloorData.getTemplate(floor.templateId);
    const container = document.getElementById("map-container");
    if (!container) return;

    container.innerHTML = `<p class="map-status-msg">Loading map...</p>`;
    try {
        const res = await fetch(template.map);
        if (!res.ok) throw new Error(`${res.status} ${template.map}`);
        container.innerHTML = await res.text();
    } catch (err) {
        container.innerHTML =
            `<p class="map-status-msg">Hindi ma-load ang mapa: ${esc(err.message)}. Tingnan ang pangalan ng file sa wwwroot/maps at sa user-floor-data.js.</p>`;
        return;
    }

    fitSvgToStage(container);
    setupRooms(floor);
    resetPanel();
}

function populateFloorSelect(selectedId) {
    const select = document.getElementById("floor-select");
    if (!select) return;
    const allFloors = FloorData.getFloors();
    select.innerHTML = allFloors
        .map(f => `<option value="${esc(f.id)}">${esc(f.name)}</option>`)
        .join("");
    if (selectedId != null) {
        select.value = String(selectedId);
    }
}

function setFloorNotice(message = "") {
    const notice = document.getElementById("floor-notice");
    if (!notice) return;
    notice.textContent = message;
    notice.hidden = !message;
}

function switchToFloor(floor, notice = "") {
    if (!floor) return;
    currentFloor = floor;
    const titleEl = document.getElementById("floor-title");
    if (titleEl) titleEl.textContent = floor.name;
    updateRoomCountBadges();
    populateFloorSelect(floor.id);
    setFloorNotice(notice);
    renderMap(floor);
}

document.addEventListener("DOMContentLoaded", () => {
    const floorSelect = document.getElementById("floor-select");
    if (floorSelect) {
        floorSelect.addEventListener("change", () => {
            const chosen = FloorData.getFloor(Number(floorSelect.value));
            if (chosen) switchToFloor(chosen);
        });
    }

    const firstFloor = FloorData.getFloors()[0];
    switchToFloor(firstFloor);
});