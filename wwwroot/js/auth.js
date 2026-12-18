(function () {
    "use strict";

    document.querySelectorAll("[data-password-toggle]").forEach(function (button) {
        button.addEventListener("click", function () {
            const input = document.getElementById(button.dataset.passwordTarget);
            if (!input) return;

            const showPassword = input.type === "password";
            input.type = showPassword ? "text" : "password";
            button.setAttribute("aria-pressed", String(showPassword));
            button.setAttribute(
                "aria-label",
                showPassword ? "Hide password" : "Show password"
            );
        });
    });

    const dropdown = document.getElementById("role-dropdown");
    const trigger = dropdown
        ? dropdown.querySelector("[data-role-dropdown-trigger]")
        : null;
    const roleInput = document.getElementById("role-input");
    const selectedText = document.getElementById("role-selected-text");
    const options = dropdown
        ? Array.from(dropdown.querySelectorAll("[data-role-value]"))
        : [];

    if (!dropdown || !trigger || !roleInput || !selectedText) return;

    function setDropdownOpen(isOpen) {
        dropdown.classList.toggle("open", isOpen);
        trigger.setAttribute("aria-expanded", String(isOpen));
    }

    function selectRole(option) {
        const role = option.dataset.roleValue;
        if (!role) return;

        roleInput.value = role;
        selectedText.textContent = option.textContent.trim();
        options.forEach(function (item) {
            const isSelected = item === option;
            item.classList.toggle("selected", isSelected);
            item.setAttribute("aria-selected", String(isSelected));
        });
        setDropdownOpen(false);
    }

    trigger.addEventListener("click", function () {
        setDropdownOpen(trigger.getAttribute("aria-expanded") !== "true");
    });

    trigger.addEventListener("keydown", function (event) {
        if (event.key === "ArrowDown" || event.key === "ArrowUp") {
            event.preventDefault();
            setDropdownOpen(true);
            const selectedOption = options.find(function (option) {
                return option.dataset.roleValue === roleInput.value;
            });
            const optionToFocus = selectedOption || options[0];
            if (optionToFocus) optionToFocus.focus();
        }
    });

    options.forEach(function (option, index) {
        option.addEventListener("click", function () {
            selectRole(option);
        });

        option.addEventListener("keydown", function (event) {
            if (event.key === "Enter" || event.key === " ") {
                event.preventDefault();
                selectRole(option);
                trigger.focus();
            } else if (event.key === "ArrowDown" || event.key === "ArrowUp") {
                event.preventDefault();
                const offset = event.key === "ArrowDown" ? 1 : -1;
                options[(index + offset + options.length) % options.length].focus();
            } else if (event.key === "Escape") {
                event.preventDefault();
                setDropdownOpen(false);
                trigger.focus();
            }
        });
    });

    document.addEventListener("click", function (event) {
        if (!dropdown.contains(event.target)) setDropdownOpen(false);
    });
})();