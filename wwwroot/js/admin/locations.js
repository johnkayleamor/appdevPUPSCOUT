(() => {
    const init = () => {
        const page = document.querySelector("[data-locations-page]");
        if (!page) return;

        const toast = page.querySelector("[data-loc-toast]");
        let toastTimer = null;

        const notify = (msg) => {
            if (!toast) return;
            toast.textContent = msg;
            toast.hidden = false;
            clearTimeout(toastTimer);
            toastTimer = setTimeout(() => {
                toast.hidden = true;
            }, 2200);
        };

        const escapeHtml = (str) =>
            String(str)
                .replaceAll("&", "&amp;")
                .replaceAll("<", "&lt;")
                .replaceAll(">", "&gt;")
                .replaceAll('"', "&quot;");

        const syncSelectOptions = (selector, options, placeholder) => {
            page.querySelectorAll(selector).forEach((sel) => {
                const currentVal = sel.value;
                sel.innerHTML =
                    `<option value="">${placeholder}</option>` +
                    options.map((opt) => `<option value="${escapeHtml(opt)}">${escapeHtml(opt)}</option>`).join("");
                if (options.includes(currentVal)) {
                    sel.value = currentVal;
                }
            });
        };

        const refreshDependentDropdowns = () => {
            const buildings = [...page.querySelectorAll('[data-list="buildings"] [data-field="name"]')]
                .map((i) => i.value.trim())
                .filter(Boolean);
            syncSelectOptions("[data-building-select]", buildings, "Building");

            const floors = [...page.querySelectorAll('[data-list="floors"] .loc-item-row')]
                .map((row) => {
                    const fName = row.querySelector('[data-field="name"]')?.value.trim() || "";
                    const bName = row.querySelector('[data-field="building"]')?.value.trim() || "";
                    return bName ? `${bName} - ${fName}` : fName;
                })
                .filter(Boolean);
            syncSelectOptions("[data-floor-select]", floors, "Floor");

            const rooms = [...page.querySelectorAll('[data-list="rooms"] .loc-item-row')]
                .map((row) => {
                    const rName = row.querySelector('[data-field="name"]')?.value.trim() || "";
                    const flName = row.querySelector('[data-field="floor"]')?.value.trim() || "";
                    return flName ? `${flName} - ${rName}` : rName;
                })
                .filter(Boolean);
            syncSelectOptions("[data-room-select]", rooms, "Room");
        };

        const buildOptionsHtml = (sourceSelector, selectedValue) => {
            const opts = [...page.querySelectorAll(`${sourceSelector} option`)].filter((o) => o.value);
            return `<option value="">Select</option>` + opts
                .map((o) => {
                    const selAttr = o.value === selectedValue ? " selected" : "";
                    return `<option value="${escapeHtml(o.value)}"${selAttr}>${escapeHtml(o.textContent)}</option>`;
                })
                .join("");
        };

        const createRow = (type, payload) => {
            const row = document.createElement("div");
            row.className = "loc-item-row";

            if (type === "building") {
                row.innerHTML = `
                    <div class="loc-inline-form">
                        <input type="text" value="${escapeHtml(payload.name)}" class="loc-input loc-flex-1" data-field="name" required />
                        <button type="button" class="loc-btn loc-btn-ghost" data-action="save">Save</button>
                    </div>
                    <button type="button" class="loc-btn loc-btn-soft-danger" data-action="delete">Delete</button>
                `;
            } else if (type === "floor") {
                row.innerHTML = `
                    <div class="loc-inline-form">
                        <input type="text" value="${escapeHtml(payload.name)}" class="loc-input loc-flex-1" data-field="name" required />
                        <select class="loc-select loc-flex-1" data-field="building" data-building-select required>${buildOptionsHtml('[data-add-form="floor"] [data-building-select]', payload.building)}</select>
                        <button type="button" class="loc-btn loc-btn-ghost" data-action="save">Save</button>
                    </div>
                    <button type="button" class="loc-btn loc-btn-soft-danger" data-action="delete">Delete</button>
                `;
            } else if (type === "room") {
                row.innerHTML = `
                    <div class="loc-inline-form">
                        <input type="text" value="${escapeHtml(payload.name)}" class="loc-input loc-flex-1" data-field="name" required />
                        <select class="loc-select loc-flex-1" data-field="floor" data-floor-select required>${buildOptionsHtml('[data-add-form="room"] [data-floor-select]', payload.floor)}</select>
                        <label class="loc-check">
                            <input type="checkbox" data-field="active" ${payload.active ? "checked" : ""} />
                            <span>Active</span>
                        </label>
                        <button type="button" class="loc-btn loc-btn-ghost" data-action="save">Save</button>
                    </div>
                    <button type="button" class="loc-btn loc-btn-soft-danger" data-action="delete">Delete</button>
                `;
            } else if (type === "equipment") {
                row.innerHTML = `
                    <div class="loc-inline-form">
                        <input type="text" value="${escapeHtml(payload.name)}" class="loc-input loc-flex-1" data-field="name" required />
                        <select class="loc-select loc-flex-1" data-field="room" data-room-select required>${buildOptionsHtml('[data-add-form="equipment"] [data-room-select]', payload.room)}</select>
                        <button type="button" class="loc-btn loc-btn-ghost" data-action="save">Save</button>
                    </div>
                    <button type="button" class="loc-btn loc-btn-soft-danger" data-action="delete">Delete</button>
                `;
            }

            return row;
        };

        page.querySelectorAll("[data-add-form]").forEach((form) => {
            form.addEventListener("submit", (e) => {
                e.preventDefault();
                const type = form.dataset.addForm;
                const nameInput = form.querySelector('[name="name"]');
                const name = nameInput?.value.trim();
                if (!name) return;

                const payload = { name };
                if (type === "floor") {
                    const sel = form.querySelector('[name="building"]');
                    if (!sel.value) return;
                    payload.building = sel.value;
                } else if (type === "room") {
                    const sel = form.querySelector('[name="floor"]');
                    if (!sel.value) return;
                    payload.floor = sel.value;
                    payload.active = Boolean(form.querySelector('[name="active"]')?.checked);
                } else if (type === "equipment") {
                    const sel = form.querySelector('[name="room"]');
                    if (!sel.value) return;
                    payload.room = sel.value;
                }

                const list = page.querySelector(`[data-list="${type}s"]`);
                list?.appendChild(createRow(type, payload));
                nameInput.value = "";
                refreshDependentDropdowns();
                notify(`Added ${name}`);
            });
        });

        page.addEventListener("click", (e) => {
            const btn = e.target.closest("[data-action]");
            if (!btn) return;
            const row = btn.closest(".loc-item-row");
            if (!row) return;

            const action = btn.dataset.action;
            const nameVal = row.querySelector('[data-field="name"]')?.value.trim() || "item";

            if (action === "delete") {
                row.remove();
                refreshDependentDropdowns();
                notify(`Deleted ${nameVal}`);
            } else if (action === "save") {
                refreshDependentDropdowns();
                notify(`Saved ${nameVal}`);
            }
        });

        refreshDependentDropdowns();
    };

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();