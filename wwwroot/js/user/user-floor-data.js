const FloorData = (() => {
    const MAX_ROOMS = 18;

    const TEMPLATES = [
        { id: "building-a", name: "Building A", map: "/maps/Floor1-2D.svg" }
    ];

    const floors = [
        {
            id: 1,
            name: "Floor 1",
            templateId: "building-a",
            rooms: {}
        }
    ];

    function isValidRoomId(roomId) {
        const match = /^room-(\d+)$/.exec(String(roomId || "").trim());
        if (!match) return false;
        const num = Number(match[1]);
        return num >= 1 && num <= MAX_ROOMS;
    }

    function getAllRoomIds() {
        return Array.from({ length: MAX_ROOMS }, (_, i) => `room-${i + 1}`);
    }

    function getFloor(id) {
        return floors.find(f => f.id === id);
    }

    function getTemplate(id) {
        return TEMPLATES.find(t => t.id === id);
    }

    function getRoomStatus(room) {
        if (!room || !Array.isArray(room.issues)) return "none";
        if (room.issues.some(i => i.status === "Unresolved")) return "red";
        if (room.issues.some(i => i.status === "In progress")) return "yellow";
        return "green";
    }

    function getPendingIssues(room) {
        if (!room || !Array.isArray(room.issues)) return [];
        return room.issues.filter(i => i.status !== "Resolved");
    }

    return {
        getMaxRooms: () => MAX_ROOMS,
        getTemplates: () => TEMPLATES,
        getTemplate,
        getFloors: () => floors,
        getFloor,
        isValidRoomId,
        getAllRoomIds,
        getRoomStatus,
        getPendingIssues
    };
})();