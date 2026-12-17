(() => {
    const MAX_BAR_HEIGHT = 110;

    const renderCard = (card) => {
        const container = card.querySelector("[data-bars]");
        const tbody = card.querySelector("[data-metric-tbody]");
        if (!container) return;

        let items = [];
        try {
            items = JSON.parse(card.getAttribute("data-items") || "[]");
        } catch {
            items = [];
        }

        container.innerHTML = "";
        if (!Array.isArray(items) || items.length === 0) {
            if (tbody) {
                const emptyRow = tbody.querySelector("[data-empty-row]");
                if (emptyRow) emptyRow.hidden = false;
            }
            return;
        }

        if (tbody) {
            const emptyRow = tbody.querySelector("[data-empty-row]");
            if (emptyRow) emptyRow.hidden = true;
            tbody.querySelectorAll("[data-generated-row]").forEach((r) => r.remove());
        }

        const maxCount = Math.max(...items.map((x) => Number(x.Count ?? x.count ?? 0)), 1);

        items.forEach((item, index) => {
            const name = String(item.Name ?? item.name ?? "");
            const count = Number(item.Count ?? item.count ?? 0);
            const heightPx = Math.max(10, Math.round((count / maxCount) * MAX_BAR_HEIGHT));

            if (tbody) {
                const tr = document.createElement("tr");
                tr.setAttribute("data-generated-row", "");

                const tdName = document.createElement("td");
                tdName.className = "mr-name-cell";
                tdName.textContent = name;

                const tdCount = document.createElement("td");
                tdCount.className = "mr-num-cell";
                tdCount.textContent = String(count);

                tr.append(tdName, tdCount);
                tbody.appendChild(tr);
            }

            const col = document.createElement("div");
            col.className = "mr-bar-col";

            const val = document.createElement("span");
            val.className = "mr-bar-val";
            val.textContent = String(count);

            const rect = document.createElement("div");
            rect.className = index === 0 ? "mr-bar-rect is-top" : "mr-bar-rect";
            rect.style.height = `${heightPx}px`;

            const label = document.createElement("span");
            label.className = "mr-bar-label";
            label.textContent = name;

            col.append(val, rect, label);
            container.appendChild(col);
        });
    };

    const init = () => {
        const page = document.querySelector("[data-most-reported-page]");
        if (!page) return;

        page.querySelectorAll("[data-chart-card]").forEach(renderCard);

        const filterForm = page.querySelector("[data-filter-form]");
        if (filterForm) {
            filterForm.addEventListener("submit", (e) => {
                // If no backend endpoint is wired yet, prevent full reload so date inputs stay interactive.
                if (!filterForm.getAttribute("action")) {
                    e.preventDefault();
                    page.querySelectorAll("[data-chart-card]").forEach(renderCard);
                }
            });
        }
    };

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();