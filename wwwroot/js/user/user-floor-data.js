const FloorData = (() => {
  const MAX_ROOMS = 18;
  const TEMPLATES = [
    { id: "main-southwing-building", name: "Main-Southwing-Building", map: "/maps/Floor1-2D.svg" }
  ];
  const IT_CATEGORIES = new Set([
    "Hardware",
    "IT Equipment"
  ]);

  const floors = [
    {
      id: 1,
      name: "Floor 1",
      templateId: "main-southwing-building",
      rooms: {}
    }
  ];

  function getAllRoomIds() {
    return Array.from({ length: MAX_ROOMS }, (_, i) => `room-${i + 1}`);
  }

  function getFloor(id) {
    return floors.find(f => f.id === id);
  }

  function getTemplate(id) {
    return TEMPLATES.find(t => t.id === id);
  }

  function getItIssues(room) {
    if (!room || !Array.isArray(room.issues)) return [];
    return room.issues.filter(i => IT_CATEGORIES.has(i.category));
  }

  function getRoomStatus(room) {
    if (!room) return "none";
    const issues = getItIssues(room);
    if (issues.some(i => i.status === "Unresolved")) return "red";
    if (issues.some(i => i.status === "In progress")) return "yellow";
    return "green";
  }

  function getOpenReportCount(room) {
    return getItIssues(room).filter(i => i.status !== "Resolved").length;
  }

  return {
    getMaxRooms: () => MAX_ROOMS,
    getTemplates: () => TEMPLATES,
    getTemplate,
    getFloors: () => floors,
    getFloor,
    getAllRoomIds,
    getRoomStatus,
    getOpenReportCount
  };
})();