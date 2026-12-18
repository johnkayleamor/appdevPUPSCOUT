const FloorData = (() => {
    const MAX_ROOMS = 18;

    const TEMPLATES = [
        { id: "main-southwing-building", name: "Main-Southwing-Building", map: "/maps/Floor1-2D.svg" }
    ];

    const TEAM_BY_CATEGORY = {
        "Hardware": "IT Equipment Personnel",
        "Software": "IT Equipment Personnel",
        "IT Equipment": "IT Equipment Personnel",
        "Facility / Maintenance": "Maintenance Personnel"
    };

    const TEAMS = ["IT Equipment Personnel", "Maintenance Personnel"];

    const floors = [
        {
            id: 1,
            name: "Floor 1",
            templateId: "main-southwing-building",
            rooms: {}
        }
    ];

    let nextFloorId = 2;

    function isValidRoomId(roomId) {
        const match = /^room-(\d+)$/.exec(String(roomId || "").trim());
        if (!match) return false;
        const num = Number(match[1]);
        return num >= 1 && num <= MAX_ROOMS;
    }

    function getAllRoomIds() {
        return Array.from({ length: MAX_ROOMS }, (_, i) => `room-${i + 1}`);
    }

    function getAvailableRoomIds(floor) {
        if (!floor || !floor.rooms) return [];
        return getAllRoomIds().filter(id => !Object.prototype.hasOwnProperty.call(floor.rooms, id));
    }

    function getFloor(id) {
        return floors.find(f => f.id === id);
    }

    function getTemplate(id) {
        return TEMPLATES.find(t => t.id === id);
    }

    function getRoomStatus(room) {
        if (!room) return "none";
        if (room.issues.some(i => i.status === "Unresolved")) return "red";
        if (room.issues.some(i => i.status === "In progress")) return "yellow";
        return "green";
    }

    function getPendingIssues(room) {
        return room ? room.issues.filter(i => i.status !== "Resolved") : [];
    }

    function getTeam(category) {
        return TEAM_BY_CATEGORY[category] ?? "Unassigned";
    }

    function addRoom(floorId, roomId, roomName) {
        const floor = getFloor(floorId);
        if (!floor) return { ok: false, error: "Floor not found." };
        if (!isValidRoomId(roomId)) {
            return { ok: false, error: `Room ID must be between room-1 and room-${MAX_ROOMS}.` };
        }
        if (floor.rooms[roomId]) {
            return { ok: false, error: `${roomId} already exists on ${floor.name}.` };
        }

        const defaultName = "Room " + roomId.replace("room-", "");
        const cleanName = String(roomName ?? "").trim() || defaultName;

        floor.rooms[roomId] = {
            name: cleanName,
            issues: []
        };

        return { ok: true, roomId, room: floor.rooms[roomId] };
    }

    function updateRoomName(floorId, roomId, newName) {
        const floor = getFloor(floorId);
        if (!floor) return { ok: false, error: "Floor not found." };
        if (!isValidRoomId(roomId)) {
            return { ok: false, error: `Room ID must be between room-1 and room-${MAX_ROOMS}.` };
        }

        const trimmed = String(newName ?? "").trim();
        if (!trimmed) {
            return { ok: false, error: "Room name cannot be empty." };
        }

        if (!floor.rooms[roomId]) {
            floor.rooms[roomId] = {
                name: trimmed,
                issues: []
            };
        } else {
            floor.rooms[roomId].name = trimmed;
        }

        return { ok: true, roomId, room: floor.rooms[roomId] };
    }

    function addFloor(floorName, templateId) {
        const trimmedName = String(floorName ?? "").trim();
        if (!trimmedName) {
            return { ok: false, error: "Please enter a floor name." };
        }

        const template = getTemplate(templateId) || TEMPLATES[0];
        if (!template) {
            return { ok: false, error: "No map template available." };
        }

        const duplicate = floors.some(f => f.name.toLowerCase() === trimmedName.toLowerCase());
        if (duplicate) {
            return { ok: false, error: `A floor named "${trimmedName}" already exists.` };
        }

        const newFloor = {
            id: nextFloorId++,
            name: trimmedName,
            templateId: template.id,
            rooms: {}
        };

        floors.push(newFloor);
        return { ok: true, floor: newFloor };
    }

    function addIssue(floorId, roomId, issueInput) {
  const floor = getFloor(floorId);
  if (!floor) return { ok: false, error: "Floor not found." };
  if (!isValidRoomId(roomId)) {
    return { ok: false, error: `Room ID must be between room-1 and room-${MAX_ROOMS}.` };
  }

  if (!floor.rooms[roomId]) {
    const defaultName = roomId.replace("room-", "Room ");
    floor.rooms[roomId] = { name: defaultName, issues: [] };
  }

  const item = String(issueInput?.item ?? "").trim();
  const title = String(issueInput?.title ?? "").trim();
  const category = String(issueInput?.category ?? "Hardware").trim();
  const description = String(issueInput?.description ?? "").trim();

  if (!item || !title) {
    return { ok: false, error: "Item and issue summary are required." };
  }

  const validStatuses = new Set(["Unresolved", "In progress", "Resolved"]);
  const status = validStatuses.has(issueInput?.status) ? issueInput.status : "Unresolved";

  const newIssue = {
    item,
    title,
    category,
    description: description || "No additional details provided.",
    status,
    reportedAt: issueInput?.reportedAt || new Date().toLocaleDateString()
  };

  floor.rooms[roomId].issues.push(newIssue);
  return { ok: true, issue: newIssue, room: floor.rooms[roomId] };
}



    return {
        getMaxRooms: () => MAX_ROOMS,
        getTemplates: () => TEMPLATES,
        getTemplate,
        getFloors: () => floors,
        getFloor,
        getTeams: () => TEAMS,
        getTeam,
        getAllRoomIds,
        getAvailableRoomIds,
        getRoomStatus,
        getPendingIssues,
        addRoom,
        updateRoomName,
        addFloor,
        addIssue
    };
})();