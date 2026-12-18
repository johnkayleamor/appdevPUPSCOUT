using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Admin")]
    public class FloorController(
        ApplicationDbContext dbContext,
        LookupCacheService lookupCacheService,
        FloorMapService floorMapService) : Controller
    {
        public async Task<IActionResult> Index(int? floorId)
        {
            ViewBag.FloorMapJson = await floorMapService.BuildJsonAsync(User, floorId);
            return View("~/Views/Admin/Floor/index.cshtml");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddFloor(string? name, int buildingId)
        {
            if (buildingId <= 0 || !await dbContext.Buildings.AnyAsync(b => b.Id == buildingId))
            {
                return BadRequest(new { ok = false, error = "Building not found." });
            }

            var trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return BadRequest(new { ok = false, error = "Please enter a floor name." });
            }

            if (trimmed.Length > 40)
            {
                return BadRequest(new { ok = false, error = "Floor name must be 40 characters or fewer." });
            }

            var existingNames = await dbContext.Floors
                .Where(f => f.BuildingId == buildingId)
                .Select(f => f.Name)
                .ToListAsync();
            if (existingNames.Any(n => string.Equals(n, trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new { ok = false, error = $"A floor named \"{trimmed}\" already exists." });
            }

            var floor = new Floor { Name = trimmed, BuildingId = buildingId };
            dbContext.Floors.Add(floor);
            await dbContext.SaveChangesAsync();
            lookupCacheService.Invalidate();

            return Json(new { ok = true, floorId = floor.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddRoom(int floorId, string? slot, string? name)
        {
            var floor = await dbContext.Floors.FindAsync(floorId);
            if (floor is null)
            {
                return BadRequest(new { ok = false, error = "Floor not found." });
            }

            if (!TryParseSlot(slot, out var slotNumber))
            {
                return BadRequest(new { ok = false, error = $"Room slot must be room-1 to room-{FloorMapService.MaxRooms}." });
            }

            var defaultName = $"Room {slotNumber}";
            var trimmed = string.IsNullOrWhiteSpace(name) ? defaultName : name.Trim();
            if (trimmed.Length > 60)
            {
                return BadRequest(new { ok = false, error = "Room name must be 60 characters or fewer." });
            }

            var activeRooms = await dbContext.Rooms
                .Where(r => r.FloorId == floorId && r.IsActive)
                .ToListAsync();

            if (activeRooms.Count >= FloorMapService.MaxRooms)
            {
                return BadRequest(new { ok = false, error = $"All {FloorMapService.MaxRooms} rooms on {floor.Name} are already configured." });
            }

            if (activeRooms.Any(r => string.Equals(r.Name.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new { ok = false, error = $"A room named \"{trimmed}\" already exists on {floor.Name}." });
            }

            var room = new Room { Name = trimmed, FloorId = floorId, IsActive = true };
            dbContext.Rooms.Add(room);
            await dbContext.SaveChangesAsync();
            lookupCacheService.Invalidate();

            return Json(new { ok = true, roomId = room.Id, floorId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameRoom(int id, string? name)
        {
            var room = await dbContext.Rooms.FindAsync(id);
            if (room is null)
            {
                return BadRequest(new { ok = false, error = "Room not found." });
            }

            if (!room.IsActive)
            {
                return BadRequest(new { ok = false, error = "Inactive rooms cannot be renamed from the map." });
            }

            var trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return BadRequest(new { ok = false, error = "Room name cannot be empty." });
            }

            if (trimmed.Length > 60)
            {
                return BadRequest(new { ok = false, error = "Room name must be 60 characters or fewer." });
            }

            var duplicate = await dbContext.Rooms
                .Where(r => r.FloorId == room.FloorId && r.IsActive && r.Id != room.Id)
                .Select(r => r.Name)
                .ToListAsync();
            if (duplicate.Any(n => string.Equals(n.Trim(), trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                return BadRequest(new { ok = false, error = $"A room named \"{trimmed}\" already exists on this floor." });
            }

            room.Name = trimmed;
            await dbContext.SaveChangesAsync();
            lookupCacheService.Invalidate();

            return Json(new { ok = true, roomId = room.Id, name = room.Name });
        }

        private static bool TryParseSlot(string? slot, out int slotNumber)
        {
            slotNumber = 0;
            if (string.IsNullOrWhiteSpace(slot)) return false;

            var trimmed = slot.Trim();
            if (!trimmed.StartsWith("room-", StringComparison.OrdinalIgnoreCase)) return false;
            if (!int.TryParse(trimmed[5..], out var parsed)) return false;
            if (parsed < 1 || parsed > FloorMapService.MaxRooms) return false;

            slotNumber = parsed;
            return true;
        }
    }
}
