(() => {
    document.querySelectorAll("[data-account-action-form]").forEach((form) => {
        form.addEventListener("submit", (event) => {
            const action = form.querySelector("[data-account-action]")?.value;
            const daysField = form.querySelector("[data-suspension-days]");
            let targetUrl = "";

            if (action === "suspend-7" || action === "suspend-30") {
                targetUrl = form.dataset.suspendUrl || "";
                if (daysField) {
                    daysField.disabled = false;
                    daysField.value = action === "suspend-7" ? "7" : "30";
                }
            } else if (action === "deactivate") {
                targetUrl = form.dataset.deactivateUrl || "";
                if (daysField) daysField.disabled = true;
            } else if (action === "reactivate") {
                targetUrl = form.dataset.reactivateUrl || "";
                if (daysField) daysField.disabled = true;
            }

            if (!targetUrl) {
                event.preventDefault();
                return;
            }

            form.action = targetUrl;
        });
    });
})();
