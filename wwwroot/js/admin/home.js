document.addEventListener("DOMContentLoaded", () => {
  const homeSection = document.querySelector('[data-ps-home="true"]');
  if (!homeSection) return;

  // Keep copyright year at 2026 or current year if later
  const yearEl = document.querySelector("[data-ps-year]");
  if (yearEl) {
    const currentYear = new Date().getFullYear();
    yearEl.textContent = currentYear > 2026 ? String(currentYear) : "2026";
  }

  // Subtle active state for 3-step How It Works items
  const stepItems = homeSection.querySelectorAll(".ps-step-item");
  stepItems.forEach((step) => {
    step.setAttribute("tabindex", "0");

    const activateStep = () => {
      stepItems.forEach((item) => item.classList.remove("is-active"));
      step.classList.add("is-active");
    };

    step.addEventListener("mouseenter", activateStep);
    step.addEventListener("focus", activateStep);
    step.addEventListener("mouseleave", () => step.classList.remove("is-active"));
    step.addEventListener("blur", () => step.classList.remove("is-active"));
  });

  // Subtle highlight state for Key Features items
  const featureCols = homeSection.querySelectorAll(".ps-feature-col");
  featureCols.forEach((col) => {
    col.setAttribute("tabindex", "0");

    col.addEventListener("click", () => {
      const alreadySelected = col.classList.contains("is-selected");
      featureCols.forEach((item) => item.classList.remove("is-selected"));
      if (!alreadySelected) {
        col.classList.add("is-selected");
      }
    });

    col.addEventListener("keydown", (event) => {
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        col.click();
      }
    });
  });
});