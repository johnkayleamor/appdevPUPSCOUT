using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Services;

public class FloorMapService(
    ApplicationDbContext dbContext,
    LookupCacheService lookupCacheService,
    UserManager<ApplicationUser> userManager)
{
    public const int MaxRooms = 18;
    private const string MapTemplateId = "main-southwing-building";

    private static readonly Regex RoomNumberPattern =
        new(@"^\s*room\s+(\d+)\s*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<string> BuildJsonAsync(ClaimsPrincipal principal, int? requestedFloorId = null)
    {
        var user = await userManager.GetUserAsync(principal);
        var buildings = lookupCacheService.GetBuildings();
        var building = buildings.FirstOrDefault();

        if (user is null || building is null)
        {
            return JsonSerializer.Serialize(new
            {
                maxRooms = MaxRooms,
                building = (object?)null,
                selectedFloorId = (int?)null,
                floors = Array.Empty<object>()
            });
        }

        var role = ResolveRole(principal);
        var canViewAllTickets = role == "Admin";
        var exposeIssues = role is "Admin" or "ITPersonnel" or "MaintenancePersonnel";

        var buildingFloors = lookupCacheService.GetFloors()
            .Where(f => f.BuildingId == building.Id)
            .OrderBy(f => f.Id)
            .ToList();

        var selectedFloorId = requestedFloorId is int requestedId && buildingFloors.Any(f => f.Id == requestedId)
            ? requestedId
            : buildingFloors.FirstOrDefault()?.Id;

        var floorIds = buildingFloors.Select(f => f.Id).ToHashSet();
        var roomsByFloor = lookupCacheService.GetRooms()
            .Where(r => r.IsActive && floorIds.Contains(r.FloorId))
            .OrderBy(r => r.Id)
            .GroupBy(r => r.FloorId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var openTickets = await dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Room != null && t.Room.Floor != null && t.Room.Floor.BuildingId == building.Id)
            .Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.InvalidSpam)
            .OrderByDescending(t => t.CreatedAt)
            .ThenByDescending(t => t.Id)
            .Select(t => new TicketIssueRow
            {
                Id = t.Id,
                RoomId = t.RoomId,
                Category = t.Category,
                Priority = t.Priority,
                Status = t.Status,
                Description = t.Description,
                EquipmentId = t.EquipmentId,
                EquipmentName = t.Equipment != null ? t.Equipment.Name : null,
                OtherEquipmentName = t.OtherEquipmentName,
                CreatedAt = t.CreatedAt,
                ReporterId = t.ReporterId,
                AssigneeId = t.AssigneeId
            })
            .ToListAsync();

        var statsByRoom = openTickets
            .GroupBy(t => t.RoomId)
            .ToDictionary(g => g.Key, g => new RoomStats(
                g.Count(),
                g.Any(t => t.Priority is TicketPriority.High or TicketPriority.Critical),
                g.Any(t => t.Status == TicketStatus.InProgress)));

        var resolvedByRoom = await dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Room != null && t.Room.Floor != null && t.Room.Floor.BuildingId == building.Id)
            .Where(t => t.Status == TicketStatus.Closed)
            .GroupBy(t => t.RoomId)
            .Select(g => new { RoomId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoomId, x => x.Count);

        var issueTickets = exposeIssues
            ? openTickets.Where(t => canViewAllTickets || t.ReporterId == user.Id || t.AssigneeId == user.Id)
            : Enumerable.Empty<TicketIssueRow>();

        if (role == "ITPersonnel")
        {
            issueTickets = issueTickets.Where(t => t.Category == TicketCategory.Hardware);
        }
        else if (role == "MaintenancePersonnel")
        {
            issueTickets = issueTickets.Where(t => t.Category == TicketCategory.Facility);
        }

        var issuesByRoom = issueTickets
            .GroupBy(t => t.RoomId)
            .ToDictionary(g => g.Key, g => g.Select(ToIssue).ToList());

        var floors = new List<object>();
        foreach (var floor in buildingFloors)
        {
            var floorRooms = roomsByFloor.GetValueOrDefault(floor.Id) ?? new List<Room>();
            var slots = AssignSlots(floorRooms);
            var rooms = new Dictionary<string, object>();

            foreach (var room in floorRooms)
            {
                if (!slots.TryGetValue(room.Id, out var slot)) continue;

                var stats = statsByRoom.GetValueOrDefault(room.Id);
                var status = stats is null
                    ? "green"
                    : stats.HasHighPriority || !stats.HasInProgress ? "red" : "yellow";

                rooms[$"room-{slot}"] = new
                {
                    id = room.Id,
                    name = room.Name,
                    status,
                    openCount = stats?.OpenCount ?? 0,
                    resolvedCount = resolvedByRoom.GetValueOrDefault(room.Id),
                    issues = issuesByRoom.GetValueOrDefault(room.Id) ?? new List<object>()
                };
            }

            floors.Add(new
            {
                id = floor.Id,
                name = floor.Name,
                templateId = MapTemplateId,
                rooms
            });
        }

        return JsonSerializer.Serialize(new
        {
            maxRooms = MaxRooms,
            role,
            building = new { id = building.Id, name = building.Name },
            selectedFloorId,
            floors
        });
    }

    private static string ResolveRole(ClaimsPrincipal principal)
    {
        if (principal.IsInRole("Admin")) return "Admin";
        if (principal.IsInRole("ITPersonnel")) return "ITPersonnel";
        if (principal.IsInRole("MaintenancePersonnel")) return "MaintenancePersonnel";
        if (principal.IsInRole("Teacher")) return "Teacher";
        if (principal.IsInRole("Student")) return "Student";
        return string.Empty;
    }

    private static Dictionary<int, int> AssignSlots(IReadOnlyList<Room> rooms)
    {
        var slots = new Dictionary<int, int>();
        var used = new HashSet<int>();

        foreach (var room in rooms)
        {
            if (!TryGetRoomNumber(room.Name, out var slot) || !used.Add(slot)) continue;
            slots[room.Id] = slot;
        }

        foreach (var room in rooms)
        {
            if (slots.ContainsKey(room.Id)) continue;

            for (var slot = 1; slot <= MaxRooms; slot++)
            {
                if (!used.Add(slot)) continue;
                slots[room.Id] = slot;
                break;
            }
        }

        return slots;
    }

    public static bool TryGetRoomNumber(string? name, out int slot)
    {
        slot = 0;
        if (string.IsNullOrWhiteSpace(name)) return false;

        var match = RoomNumberPattern.Match(name);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, out var number)) return false;
        if (number is < 1 or > MaxRooms) return false;

        slot = number;
        return true;
    }

    private static object ToIssue(TicketIssueRow ticket)
    {
        var description = (ticket.Description ?? string.Empty).Trim();
        var title = description.Length == 0
            ? "Reported issue"
            : description.Length <= 70 ? description : description[..67] + "...";

        var item = ticket.EquipmentId is not null
            ? ticket.EquipmentName ?? "Equipment"
            : EquipmentKey.CleanOtherName(ticket.OtherEquipmentName) is { Length: > 0 } other
                ? other
                : "Other";

        var category = ticket.Category == TicketCategory.Facility
            ? "Facility / Maintenance"
            : "Hardware";

        var issueStatus = ticket.Status == TicketStatus.InProgress
            && ticket.Priority is not (TicketPriority.High or TicketPriority.Critical)
                ? "In progress"
                : "Unresolved";

        return new
        {
            id = ticket.Id,
            item,
            title,
            description,
            category,
            status = issueStatus,
            reportedAt = DateTime.SpecifyKind(ticket.CreatedAt, DateTimeKind.Utc)
                .ToLocalTime()
                .ToString("MMM d, yyyy h:mm tt")
        };
    }

    private sealed record RoomStats(int OpenCount, bool HasHighPriority, bool HasInProgress);

    private sealed class TicketIssueRow
    {
        public int Id { get; init; }
        public int RoomId { get; init; }
        public TicketCategory Category { get; init; }
        public TicketPriority Priority { get; init; }
        public TicketStatus Status { get; init; }
        public string Description { get; init; } = string.Empty;
        public int? EquipmentId { get; init; }
        public string? EquipmentName { get; init; }
        public string? OtherEquipmentName { get; init; }
        public DateTime CreatedAt { get; init; }
        public string ReporterId { get; init; } = string.Empty;
        public string? AssigneeId { get; init; }
    }
}
