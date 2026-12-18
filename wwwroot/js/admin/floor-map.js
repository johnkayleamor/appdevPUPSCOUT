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
let selectedRoomId = null;
let isEditingRoomName = false;
const floorMapConfig = document.getElementById("floorMapData");

function showFormError(errorElement, message) {
    if (!errorElement) return;
    errorElement.textContent = message;
    errorElement.hidden = false;
}

async function postForm(url, values) {
    const token = floorMapConfig?.querySelector('input[name="__RequestVerificationToken"]')?.value;
    if (!url || !token) {
        throw new Error("The floor map form is missing a required security token. Refresh and try again.");
    }

    const body = new URLSearchParams();
    Object.entries(values).forEach(([key, value]) => body.set(key, String(value)));

    const response = await fetch(url, {
        method: "POST",
        headers: {
            "Accept": "application/json",
            "Content-Type": "application/x-www-form-urlencoded; charset=UTF-8",
            "RequestVerificationToken": token
        },
        credentials: "same-origin",
        body
    });

    let result;
    try {
        result = await response.json();
    } catch {
        throw new Error("The server returned an invalid response. Refresh and try again.");
    }

    if (!response.ok || result.ok !== true) {
        throw new Error(result.error || "The change could not be saved.");
    }

    return result;
}

function reloadFloor(floorId) {
    window.location.assign(`${window.location.pathname}?floorId=${encodeURIComponent(floorId)}`);
}

function esc(value) {
    return String(value).replace(/[&<>"']/g, c => ({
        "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;"
    }[c]));
}

function openDialog(dialog) {
    if (!dialog) return;
    if (typeof dialog.showModal === "function") {
        dialog.showModal();
    } else {
        dialog.setAttribute("open", "");
    }
}

function closeDialog(dialog) {
    if (!dialog) return;
    if (typeof dialog.close === "function") {
        dialog.close();
    } else {
        dialog.removeAttribute("open");
    }
}

function getAvailableSvgRoomIds() {
    const allIds = FloorData.getAllRoomIds();
    const available = FloorData.getAvailableRoomIds(currentFloor);
    return available.filter(id => allIds.includes(id) && document.querySelector(`#map-container #${CSS.escape(id)}`));
}

function updateRoomCountBadges() {
    const maxRooms = FloorData.getMaxRooms();
    const label = `${maxRooms} rooms`;
    const toolbarBadge = document.getElementById("toolbar-room-count");
    const mapBadge = document.getElementById("map-room-pill");
    if (toolbarBadge) toolbarBadge.textContent = label;
    if (mapBadge) mapBadge.textContent = label;
}

function syncAddRoomButtonState() {
    const btn = document.getElementById("add-room-btn");
    if (!btn || !currentFloor) return;
    const hasAvailable = getAvailableSvgRoomIds().length > 0;
    btn.disabled = !hasAvailable;
    btn.title = hasAvailable
        ? `Add an unconfigured room to ${currentFloor.name}`
        : `All rooms (room-1 to room-${FloorData.getMaxRooms()}) on ${currentFloor.name} are already configured`;
}

function resetPanel() {
    selectedRoomId = null;
    isEditingRoomName = false;
    document.getElementById("room-panel").innerHTML = `
        <div class="details-kicker">ROOM DETAILS</div>
        <p class="details-empty">Select a room on the map to view its details.</p>
    `;
}

function renderIssue(i) {
    let ticketLink = "";
    if (Number.isInteger(Number(i.id)) && floorMapConfig.dataset.ticketUrl) {
        const url = new URL(floorMapConfig.dataset.ticketUrl, window.location.origin);
        url.searchParams.set("id", i.id);
        ticketLink = `<a href="${esc(url.href)}">View ticket</a>`;
    }

    return `
        <li class="issue">
            <details>
                <summary>
                    <b>${esc(i.item)}</b> – ${esc(i.title)}
                    <span class="pill ${ISSUE_PILL[i.status] ?? "green"}">${esc(i.status)}</span>
                </summary>
                <p class="issue-desc">${esc(i.description)}</p>
                <p class="issue-meta">${esc(i.category)} · Reported ${esc(i.reportedAt)}</p>
                ${ticketLink}
            </details>
        </li>`;
}

function renderTicketActionsHtml(isConfigured) {
  return `
    <div class="room-ticket-actions">
      <button type="button" id="btn-view-ticket" class="btn-ticket-gray"${isConfigured ? "" : " disabled"}>View tickets</button>
      <button type="button" id="btn-report-problem" class="btn-ticket-blue"${isConfigured ? "" : " disabled"}>Report a problem</button>
    </div>
  `;
}


function showRoomSummary(floor, svgRoomId) {
    selectedRoomId = svgRoomId;
    const panel = document.getElementById("room-panel");
    const room = floor.rooms[svgRoomId];
    const roomName = room ? room.name : "Room " + svgRoomId.replace("room-", "");

    const editFormHtml = isEditingRoomName
        ? `
            <div class="room-edit-box">
                <input id="edit-room-name-input" type="text" class="field-input" value="${esc(roomName)}" maxlength="60" />
                <div class="room-edit-actions">
                    <button id="btn-save-room-name" type="button" class="btn-solid-crimson btn-compact">Save</button>
                    <button id="btn-cancel-room-name" type="button" class="btn-secondary btn-compact">Cancel</button>
                </div>
                <p id="edit-room-feedback" class="form-error" aria-live="polite" hidden></p>
            </div>`
        : `
            <div class="room-header-row">
                <h3 class="room-heading">${esc(roomName)}</h3>
                <button id="btn-edit-room-name" type="button" class="btn-solid-crimson btn-compact">Edit Name</button>
            </div>`;

    if (!room) {
        panel.innerHTML = `
            <div class="details-kicker">ROOM DETAILS</div>
            <div class="room-header-row"><h3 class="room-heading">${esc(roomName)}</h3></div>
            <div class="status-badge-pill status-none">
                <i class="dot gray"></i>
                <span>${esc(STATUS_TEXT.none)}</span>
            </div>
            <hr class="details-divider" />
            <div class="setup-prompt">
                <div class="setup-title">Set up this room</div>
                <p class="setup-copy">Not configured yet. Use "+ Add Room" above to set it up.</p>
            </div> ${renderTicketActionsHtml(false)} `;

        return;
    }

    const status = FloorData.getRoomStatus(room);
    const pending = FloorData.getPendingIssues(room);
    const resolvedCount = Number(room.resolvedCount) || Math.max(0, room.issues.length - pending.length);

    const groups = {};
    pending.forEach(i => (groups[FloorData.getTeam(i.category)] ??= []).push(i));
    const teamOrder = [...FloorData.getTeams(), "Unassigned"].filter(t => groups[t]);
    const teamsHtml = teamOrder.length
        ? teamOrder.map(team => `
            <h4 class="team-heading">${esc(team)} (${groups[team].length})</h4>
            <ul class="issue-list">${groups[team].map(renderIssue).join("")}</ul>`).join("")
        : `<p class="setup-copy">No pending issues</p>`;

    panel.innerHTML = `
        <div class="details-kicker">ROOM DETAILS</div>
        ${editFormHtml}
        <div class="status-badge-pill status-${status}">
            <i class="dot ${status}"></i>
            <span>${esc(STATUS_TEXT[status] ?? "No open reports")}</span>
        </div>
        <hr class="details-divider" />
        <p class="pending-count"><b>Pending reports:</b> ${pending.length}</p>
        ${teamsHtml}
        ${resolvedCount ? `<p class="resolved-note">Resolved: ${resolvedCount}</p>` : ""} ${renderTicketActionsHtml(true)}`;

    bindRoomSummaryEvents(floor, svgRoomId);
}

function bindRoomSummaryEvents(floor, svgRoomId) {
    const editBtn = document.getElementById("btn-edit-room-name");
    if (editBtn) {
        editBtn.addEventListener("click", () => {
            isEditingRoomName = true;
            showRoomSummary(floor, svgRoomId);
            const input = document.getElementById("edit-room-name-input");
            if (input) {
                input.focus();
                input.select();
            }
        });
    }

    const cancelBtn = document.getElementById("btn-cancel-room-name");
    if (cancelBtn) {
        cancelBtn.addEventListener("click", () => {
            isEditingRoomName = false;
            showRoomSummary(floor, svgRoomId);
        });
    }

    const saveBtn = document.getElementById("btn-save-room-name");
    const editInput = document.getElementById("edit-room-name-input");
    const editFeedback = document.getElementById("edit-room-feedback");

    if (saveBtn && editInput) {
        const handleSave = async () => {
            const room = floor.rooms[svgRoomId];
            if (!room?.id) {
                showFormError(editFeedback, "Add this room to the floor before renaming it.");
                return;
            }

            saveBtn.disabled = true;
            try {
                await postForm(floorMapConfig.dataset.renameRoomUrl, {
                    id: room.id,
                    name: editInput.value
                });
                reloadFloor(floor.id);
            } catch (error) {
                showFormError(editFeedback, error.message);
                saveBtn.disabled = false;
            }
        };

        saveBtn.addEventListener("click", handleSave);
        editInput.addEventListener("keydown", e => {
            if (e.key === "Enter") {
                e.preventDefault();
                handleSave();
            } else if (e.key === "Escape") {
                isEditingRoomName = false;
                showRoomSummary(floor, svgRoomId);
            }
        });
    }

  const viewTicketBtn = document.getElementById("btn-view-ticket");
  const reportProblemBtn = document.getElementById("btn-report-problem");

  if (viewTicketBtn) {
    viewTicketBtn.addEventListener("click", () => {
      const room = floor.rooms[svgRoomId];
      const dialog = document.getElementById("view-ticket-dialog");
      const titleEl = document.getElementById("view-ticket-title");
      const bodyEl = document.getElementById("view-ticket-body");

      if (titleEl) titleEl.textContent = `${room?.name || svgRoomId} — Tickets`;
      if (bodyEl) {
        const issues = room?.issues || [];
        bodyEl.innerHTML = issues.length
          ? `<ul class="issue-list">${issues.map(renderIssue).join("")}</ul>`
          : `<p class="setup-copy">No tickets reported for this room yet.</p>`;
      }
      openDialog(dialog);
    });
  }

  if (reportProblemBtn) {
    reportProblemBtn.addEventListener("click", () => {
      const room = floor.rooms[svgRoomId];
      if (!room?.id || !floorMapConfig.dataset.reportUrl) return;

      const params = new URLSearchParams({
        buildingId: String(FloorData.getBuildingId()),
        floorId: String(floor.id),
        roomId: String(room.id),
        source: "Map"
      });
      window.location.assign(`${floorMapConfig.dataset.reportUrl}?${params}`);
    });
  }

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
        const status = FloorData.getRoomStatus(floor.rooms[el.id]);
        applyRoomStatusClass(el, status);
        syncRoomLabelVisual(floor, el.id);

        if (!el.dataset.roomBound) {
            el.dataset.roomBound = "true";
            el.addEventListener("click", () => {
                isEditingRoomName = false;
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
    container.innerHTML = "<p class=\"map-status-msg\">Loading map...</p>";
    try {
        const res = await fetch(template.map);
        if (!res.ok) throw new Error(res.status + " " + template.map);
        container.innerHTML = await res.text();
    } catch (err) {
        container.innerHTML =
            `<p class="map-status-msg">Unable to load the map: ${esc(err.message)}. Check the SVG file in wwwroot/maps.</p>`;
        syncAddRoomButtonState();
        return;
    }
    fitSvgToStage(container);
    setupRooms(floor);
    resetPanel();
    syncAddRoomButtonState();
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

function populateTemplateSelect() {
    const templateSelect = document.getElementById("new-floor-template");
    if (!templateSelect) return;
    templateSelect.innerHTML = FloorData.getTemplates()
        .map(t => `<option value="${esc(t.id)}">${esc(t.name)}</option>`)
        .join("");
}

function populateRoomSlotSelect() {
    const slotSelect = document.getElementById("new-room-slot");
    const submitBtn = document.getElementById("add-room-submit");
    if (!slotSelect) return;

    const availIds = getAvailableSvgRoomIds();
    slotSelect.innerHTML = availIds
        .map(id => `<option value="${esc(id)}">${esc(id.replace("room-", "Room "))} (${esc(id)})</option>`)
        .join("");

    if (submitBtn) submitBtn.disabled = availIds.length === 0;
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

function setupFloorAndRoomControls() {
    const floorSelect = document.getElementById("floor-select");
    const addFloorBtn = document.getElementById("add-floor-btn");
    const addRoomBtn = document.getElementById("add-room-btn");

    const floorDialog = document.getElementById("add-floor-dialog");
    const floorForm = document.getElementById("add-floor-form");
    const floorNameInput = document.getElementById("new-floor-name");
    const floorCancelBtn = document.getElementById("add-floor-cancel");
    const floorErrorEl = document.getElementById("add-floor-error");

    const roomDialog = document.getElementById("add-room-dialog");
    const roomForm = document.getElementById("add-room-form");
    const roomSlotSelect = document.getElementById("new-room-slot");
    const roomCancelBtn = document.getElementById("add-room-cancel");
    const roomErrorEl = document.getElementById("add-room-error");

    populateTemplateSelect();

    if (floorSelect) {
        floorSelect.addEventListener("change", () => {
            const chosen = FloorData.getFloor(Number(floorSelect.value));
            if (chosen) switchToFloor(chosen);
        });
    }

    if (addFloorBtn && floorDialog) {
        addFloorBtn.addEventListener("click", () => {
            if (floorErrorEl) {
                floorErrorEl.textContent = "";
                floorErrorEl.hidden = true;
            }
            if (floorNameInput) {
                floorNameInput.value = `Floor ${FloorData.getFloors().length + 1}`;
            }
            populateTemplateSelect();
            openDialog(floorDialog);
            floorNameInput?.focus();
            floorNameInput?.select();
        });
    }

    if (floorCancelBtn && floorDialog) {
        floorCancelBtn.addEventListener("click", () => closeDialog(floorDialog));
    }

    if (floorForm && floorDialog) {
        floorForm.addEventListener("submit", async e => {
            e.preventDefault();
            const submitButton = document.getElementById("add-floor-submit");
            if (!floorNameInput || !FloorData.getBuildingId()) {
                showFormError(floorErrorEl, "A building is required before adding a floor.");
                return;
            }

            if (submitButton) submitButton.disabled = true;
            try {
                const result = await postForm(floorMapConfig.dataset.addFloorUrl, {
                    name: floorNameInput.value,
                    buildingId: FloorData.getBuildingId()
                });
                reloadFloor(result.floorId);
            } catch (error) {
                showFormError(floorErrorEl, error.message);
                if (submitButton) submitButton.disabled = false;
            }
        });
    }

    if (addRoomBtn && roomDialog) {
        addRoomBtn.addEventListener("click", () => {
            if (!currentFloor) return;
            if (roomErrorEl) {
                roomErrorEl.textContent = "";
                roomErrorEl.hidden = true;
            }
            populateRoomSlotSelect();
            openDialog(roomDialog);
            roomSlotSelect?.focus();
        });
    }

    if (roomCancelBtn && roomDialog) {
        roomCancelBtn.addEventListener("click", () => closeDialog(roomDialog));
    }

    if (roomForm && roomDialog) {
        roomForm.addEventListener("submit", async e => {
            e.preventDefault();
            if (!currentFloor || !roomSlotSelect) return;

            const roomId = roomSlotSelect.value;
            const defaultName = roomId.replace("room-", "Room ");
            const submitButton = document.getElementById("add-room-submit");
            if (submitButton) submitButton.disabled = true;
            try {
                await postForm(floorMapConfig.dataset.addRoomUrl, {
                    floorId: currentFloor.id,
                    slot: roomId,
                    name: defaultName
                });
                reloadFloor(currentFloor.id);
            } catch (error) {
                showFormError(roomErrorEl, error.message);
                if (submitButton) submitButton.disabled = false;
            }
        });
    }

    const viewTicketDialog = document.getElementById("view-ticket-dialog");
    document.getElementById("view-ticket-close")?.addEventListener("click", () => closeDialog(viewTicketDialog));
    document.getElementById("view-ticket-done")?.addEventListener("click", () => closeDialog(viewTicketDialog));

}

document.addEventListener("DOMContentLoaded", () => {
    setupFloorAndRoomControls();
    const floor = FloorData.getFloor(FloorData.getSelectedFloorId()) || FloorData.getFloors()[0];
    if (!floor) {
        setFloorNotice("No floors are configured yet. Use + Add Floor to create one.");
        return;
    }
    switchToFloor(floor);
});