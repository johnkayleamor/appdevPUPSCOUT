document.addEventListener("DOMContentLoaded", function () {
  const drawer = document.getElementById("sidebarDrawer");
  const backdrop = document.getElementById("sidebarBackdrop");
  if (!drawer || !backdrop) return;

  function setDrawerOpen(isOpen) {
    drawer.classList.toggle("open", isOpen);
    backdrop.classList.toggle("open", isOpen);
  }

  document.querySelectorAll("[data-drawer-toggle]").forEach(function (button) {
    button.addEventListener("click", function () {
      setDrawerOpen(!drawer.classList.contains("open"));
    });
  });

  document.querySelectorAll("[data-drawer-close]").forEach(function (button) {
    button.addEventListener("click", function () {
      setDrawerOpen(false);
    });
  });

  document.addEventListener("keydown", function (event) {
    if (event.key === "Escape") setDrawerOpen(false);
  });
});