(() => {
    const init = () => {
        const table = document.querySelector("[data-reports]");
        if (!table) return;

        const page = table.closest(".cr");
        const pills = [...page.querySelectorAll("[data-filter]")];
        const form = page.querySelector("[data-lookup-form]");
        const search = page.querySelector("[data-lookup]");
        const count = page.querySelector("[data-count]");
        const empty = table.querySelector("[data-empty]");
        let filter = "all";

        const refresh = () => {
            const term = search.value.trim().toUpperCase();
            let shown = 0;

        
            table.querySelectorAll("tr[data-group]").forEach((row) => {
                const match =
                    (filter === "all" || row.dataset.group === filter) &&
                    row.cells[0].textContent.toUpperCase().includes(term);

                row.hidden = !match;
                if (match) shown++;
            });

            count.textContent = `${shown} ${shown === 1 ? "report" : "reports"}`;
            empty.hidden = shown > 0;
        };

        pills.forEach((pill) =>
            pill.addEventListener("click", () => {
                filter = pill.dataset.filter;
                pills.forEach((other) => other.classList.toggle("active", other === pill));
                refresh();
            })
        );

        form.addEventListener("submit", (event) => {
            event.preventDefault();
            refresh();
        });

      
        search.addEventListener("input", () => {
            if (!search.value.trim()) refresh();
        });
    };

    if (document.readyState === "loading") {
        document.addEventListener("DOMContentLoaded", init);
    } else {
        init();
    }
})();
