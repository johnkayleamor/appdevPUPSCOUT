document.addEventListener("submit", function (event) {
    const form = event.target.closest("form[data-confirm-conversion]");
    if (!form) return;

    const message = form.dataset.confirmMessage;
    if (message && !window.confirm(message)) {
        event.preventDefault();
    }
});
