const FloorData = (() => {
    const TEMPLATES = [
        { id: "main-southwing-building", name: "Main-Southwing-Building", map: "/maps/Floor1-2D.svg" }
    ];

    const TEAMS = ["IT Equipment Personnel", "Maintenance Personnel"];

    const TEAM_BY_CATEGORY = {
        "Hardware": "IT Equipment Personnel",
        "IT Equipment": "IT Equipment Personnel",
        "Facility / Maintenance": "Maintenance Personnel",
        "Facility": "Maintenance Personnel"
    };

    const dataElement = document.getElementById("floorMapData");
    if (!dataElement) {
        throw new Error("Server-provided floor map data is missing.");
    }

    let payload;
    try {
        payload = JSON.parse(dataElement.dataset.floorData || "{}");
    } catch {
        throw new Error("Server-provided floor map data is invalid.");
    }

    const MAX_ROOMS = Number(payload.maxRooms) || 18;
    const floors = (Array.isArray(payload.floors) ? payload.floors : []).map(f => ({
        id: Number(f.id),
        name: String(f.name || ""),
        templateId: f.templateId || TEMPLATES[0].id,
        rooms: f.rooms && typeof f.rooms === "object" ? f.rooms : {}
    }));

    function getAllRoomIds() {
        return Array.from({ length: MAX_ROOMS }, (_, i) => `room-${i + 1}`);
    }

    function getAvailableRoomIds(floor) {
        if (!floor || !floor.rooms) return [];
        return getAllRoomIds().filter(id => !Object.prototype.hasOwnProperty.call(floor.rooms, id));
    }

    function getFloor(id) {
        const numericId = Number(id);
        return floors.find(f => f.id === numericId);
    }

    function getTemplate(id) {
        return TEMPLATES.find(t => t.id === id) || TEMPLATES[0];
    }

    function getPendingIssues(room) {
        return room && Array.isArray(room.issues) ? room.issues : [];
    }

    function getOpenReportCount(room) {
        if (!room) return 0;
        if (typeof room.openCount === "number") return room.openCount;
        return getPendingIssues(room).filter(i => i.status !== "Resolved").length;
    }

    function getRoomStatus(room) {
        if (!room) return "none";
        if (["green", "yellow", "red", "none"].includes(room.status)) return room.status;

        const issues = getPendingIssues(room);
        if (issues.some(i => i.status === "Unresolved")) return "red";
        if (issues.some(i => i.status === "In progress")) return "yellow";
        return "green";
    }

    function getResolvedCount(room) {
        return room && typeof room.resolvedCount === "number" ? room.resolvedCount : 0;
    }

    function getTeam(category) {
        return TEAM_BY_CATEGORY[category] ?? "Unassigned";
    }

    function unsupported() {
        return { ok: false, error: "This change must be saved by an administrator." };
    }

    return {
        getMaxRooms: () => MAX_ROOMS,
        getTemplates: () => TEMPLATES,
        getTemplate,
        getFloors: () => floors,
        getFloor,
        getBuildingId: () => payload.building?.id ?? null,
        getSelectedFloorId: () => payload.selectedFloorId != null ? Number(payload.selectedFloorId) : null,
        getBuilding: () => payload.building || null,
        getRole: () => payload.role || "",
        getTeams: () => TEAMS,
        getTeam,
        getAllRoomIds,
        getAvailableRoomIds,
        getRoomStatus,
        getOpenReportCount,
        getPendingIssues,
        getResolvedCount,
        addRoom: unsupported,
        updateRoomName: unsupported,
        addFloor: unsupported
    };
})();
