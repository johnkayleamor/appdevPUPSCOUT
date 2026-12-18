document.addEventListener("DOMContentLoaded", () => {
  const privacySection = document.querySelector('[data-ps-privacy="true"]');
  if (!privacySection) return;

  const collectItems = privacySection.querySelectorAll(".ps-collect-item");
  collectItems.forEach((item) => {
    item.setAttribute("tabindex", "0");

    item.addEventListener("click", () => {
      const alreadySelected = item.classList.contains("is-selected");
      collectItems.forEach((el) => el.classList.remove("is-selected"));
      if (!alreadySelected) {
        item.classList.add("is-selected");
      }
    });

    item.addEventListener("keydown", (event) => {
      if (event.key === "Enter" || event.key === " ") {
        event.preventDefault();
        item.click();
      }
    });
  });
});