(() => {
    const applyStatusStyle = (pillEl, labelEl, nextStatus) => {
        if (!pillEl || !labelEl) return;
        pillEl.classList.remove("is-active", "is-suspended", "is-inactive");

        const normalized = String(nextStatus || "").toLowerCase();
        if (normalized.includes("suspend")) {
            pillEl.classList.add("is-suspended");
            labelEl.textContent = nextStatus;
        } else if (normalized.includes("deactivat") || normalized.includes("inactive")) {
            pillEl.classList.add("is-inactive");
            labelEl.textContent = "Inactive";
        } else {
            pillEl.classList.add("is-active");
            labelEl.textContent = "Active";
        }
    };

    const init = () => {
        const page = document.querySelector("[data-user-management-page]");
        if (!page) return;

        const list = page.querySelector("[data-user-list]");
        const countEl = page.querySelector("[data-user-count]");
        const emptyEl = page.querySelector("[data-um-empty]");
        const toast = page.querySelector("[data-um-toast]");
        const template = page.querySelector("[data-user-card-template]");
        let toastTimer = null;

        const notify = (msg) => {
            if (!toast) return;
            toast.textContent = msg;
            toast.hidden = false;
            clearTimeout(toastTimer);
            toastTimer = setTimeout(() => {
                toast.hidden = true;
            }, 2400);
        };

        const syncCount = () => {
            if (!list) return;
            const cards = list.querySelectorAll("[data-user-card]");
            if (countEl) {
                countEl.textContent = `${cards.length} ${cards.length === 1 ? "user" : "users"}`;
            }
            if (emptyEl) {
                emptyEl.hidden = cards.length > 0;
            }
        };

        
        window.UserManagementUI = {
            addUser: ({ email = "", roles = [], status = "Active", invalidReports = 0 } = {}) => {
                if (!template || !list) return null;
                const fragment = template.content.cloneNode(true);
                const card = fragment.querySelector("[data-user-card]");

                const emailEl = card.querySelector("[data-user-email]");
                const roleTextEl = card.querySelector("[data-current-role-text]");
                const roleSelect = card.querySelector("[data-role-select]");
                const invalidEl = card.querySelector("[data-invalid-count]");
                const pillEl = card.querySelector("[data-status-pill]");
                const statusLabelEl = card.querySelector("[data-status-label]");

                const roleList = Array.isArray(roles) && roles.length ? roles : ["Student"];
                if (emailEl) emailEl.textContent = email;
                if (roleTextEl) roleTextEl.textContent = `Current role: ${roleList.join(", ")}`;
                if (roleSelect && roleList[0]) roleSelect.value = roleList[0];
                if (invalidEl) invalidEl.textContent = String(invalidReports);

                card.dataset.status = status;
                applyStatusStyle(pillEl, statusLabelEl, status);

                list.appendChild(card);
                syncCount();
                return card;
            },
            clearUsers: () => {
                if (!list) return;
                list.querySelectorAll("[data-user-card]").forEach((c) => c.remove());
                syncCount();
            }
        };

        page.querySelectorAll("[data-user-card]").forEach((card) => {
            const pillEl = card.querySelector("[data-status-pill]");
            const statusLabelEl = card.querySelector("[data-status-label]");
            applyStatusStyle(pillEl, statusLabelEl, card.dataset.status || statusLabelEl?.textContent || "Active");
        });

        page.addEventListener("submit", (e) => {
            const card = e.target.closest("[data-user-card]");
            if (!card) return;
            e.preventDefault();

            const email = card.querySelector("[data-user-email]")?.textContent?.trim() || "User";

            if (e.target.matches("[data-role-form]")) {
                const selectedRole = card.querySelector("[data-role-select]")?.value;
                if (!selectedRole) return;
                const roleTextEl = card.querySelector("[data-current-role-text]");
                if (roleTextEl) roleTextEl.textContent = `Current role: ${selectedRole}`;
                notify(`Saved role "${selectedRole}" for ${email}`);
            } else if (e.target.matches("[data-action-form]")) {
                const actionVal = card.querySelector("[data-action-select]")?.value;
                const reasonVal = card.querySelector("[data-action-reason]")?.value?.trim() || "";
                if (!actionVal) return;

                const pillEl = card.querySelector("[data-status-pill]");
                const statusLabelEl = card.querySelector("[data-status-label]");
                const nextStatus = actionVal === "Reactivate" ? "Active" : actionVal;

                card.dataset.status = nextStatus;
                applyStatusStyle(pillEl, statusLabelEl, nextStatus);

                const reasonNote = reasonVal ? ` (${reasonVal})` : "";
                notify(`Applied "${actionVal}" to ${email}${reasonNote}`);
            }
        });

        syncCount();
    };

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();