using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers;

[Authorize]
public class TicketsController(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    Services.TicketWorkflowService ticketWorkflowService,
    Microsoft.AspNetCore.Identity.UI.Services.IEmailSender emailSender,
    Services.AuditService auditService,
    Services.NotificationService notificationService,
    Services.LookupCacheService lookupCacheService,
    Services.ReportSubmissionLimiter submissionLimiter) : Controller
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly Services.TicketWorkflowService _ticketWorkflowService = ticketWorkflowService;
    private readonly Microsoft.AspNetCore.Identity.UI.Services.IEmailSender _emailSender = emailSender;
    private readonly Services.AuditService _auditService = auditService;
    private readonly Services.NotificationService _notificationService = notificationService;
    private readonly Services.LookupCacheService _lookupCacheService = lookupCacheService;
    private readonly Services.ReportSubmissionLimiter _submissionLimiter = submissionLimiter;

    public IActionResult Create(int? buildingId, int? floorId, int? roomId, string? source)
    {
        return RedirectToDesignReportPage(buildingId, floorId, roomId, source);
    }

    private void LoadCreateViewData()
    {
        ViewBag.Buildings = _lookupCacheService.GetBuildings();
        ViewBag.Floors = _lookupCacheService.GetFloors();
        ViewBag.Rooms = _lookupCacheService.GetRooms().Where(r => r.IsActive).OrderBy(r => r.Name).ToList();
        ViewBag.Equipment = _lookupCacheService.GetEquipment().Where(e => e.Room != null && e.Room!.IsActive).OrderBy(e => e.Name).ToList();
    }

    [HttpGet]
    public IActionResult GetBuildings()
    {
        var buildings = _dbContext.Buildings
            .OrderBy(b => b.Name)
            .Select(b => new { id = b.Id, name = b.Name })
            .ToList();
        return Json(buildings);
    }

    [HttpGet]
    public IActionResult GetFloors(int buildingId)
    {
        var floors = _dbContext.Floors
            .Where(f => f.BuildingId == buildingId)
            .OrderBy(f => f.Name)
            .Select(f => new { id = f.Id, name = f.Name })
            .ToList();
        return Json(floors);
    }

    [HttpGet]
    public IActionResult FloorsByBuilding(int buildingId) => GetFloors(buildingId);

    [HttpGet]
    public IActionResult GetFloorsByBuilding(int buildingId) => GetFloors(buildingId);

    [HttpGet]
    public IActionResult GetRooms(int floorId)
    {
        var rooms = _dbContext.Rooms
            .Where(r => r.FloorId == floorId)
            .OrderBy(r => r.Name)
            .Select(r => new { id = r.Id, name = r.Name, isActive = r.IsActive, status = r.IsActive ? "Active" : "Inactive" })
            .ToList();
        return Json(rooms);
    }

    [HttpGet]
    public IActionResult RoomsByFloor(int floorId) => GetRooms(floorId);

    [HttpGet]
    public IActionResult GetRoomsByFloor(int floorId) => GetRooms(floorId);

    [HttpGet]
    public async Task<IActionResult> GetOpenTickets(int roomId, int? equipmentId, string? otherName)
    {
        if (roomId <= 0) return BadRequest();

        var realEquipmentId = equipmentId is > 0 ? equipmentId : null;
        var cleanedOtherName = EquipmentKey.CleanOtherName(otherName);
        var hasOtherName = cleanedOtherName.Length > 0;

        // Exactly one key is required.
        if (realEquipmentId.HasValue == hasOtherName) return BadRequest();

        var validRoom = await _dbContext.Rooms
            .AsNoTracking()
            .AnyAsync(r => r.Id == roomId
                && r.IsActive
                && r.Floor != null
                && r.Floor.Building != null);
        if (!validRoom) return BadRequest();

        string? normalizedOtherName = null;
        if (realEquipmentId is int validEquipmentId)
        {
            var validEquipment = await _dbContext.Equipment
                .AsNoTracking()
                .AnyAsync(e => e.Id == validEquipmentId && e.RoomId == roomId);
            if (!validEquipment) return BadRequest();
        }
        else
        {
            if (!EquipmentKey.IsValidOtherName(cleanedOtherName)) return BadRequest();
            normalizedOtherName = EquipmentKey.NormalizeOtherName(cleanedOtherName);

            var matchesExistingEquipment = await _dbContext.Equipment
                .AsNoTracking()
                .Where(e => e.RoomId == roomId)
                .Select(e => e.Name)
                .ToListAsync();
            if (matchesExistingEquipment.Any(name => EquipmentKey.NormalizeOtherName(name) == normalizedOtherName))
            {
                return BadRequest();
            }
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var isAdmin = User.IsInRole("Admin");
        var openStatuses = new[] { TicketStatus.Pending, TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.PendingVerification };

        // Keep the warning available to every signed-in user, but only load the
        // fields needed for the warning. Full ticket data stays on Details.
        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.RoomId == roomId && openStatuses.Contains(t.Status));

        query = realEquipmentId is int selectedEquipmentId
            ? query.Where(t => t.EquipmentId == selectedEquipmentId && t.OtherEquipmentNameNormalized == null)
            : query.Where(t => t.EquipmentId == null && t.OtherEquipmentNameNormalized == normalizedOtherName);

        // Only tickets this user may open are returned.
        query = isAdmin
            ? query
            : query.Where(t => t.ReporterId == user.Id || t.AssigneeId == user.Id);

        var tickets = await query
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new
            {
                t.Id,
                t.TrackingNumber,
                t.Status,
                t.CreatedAt,
                t.ReporterId,
                t.AssigneeId
            })
            .ToListAsync();

        var result = tickets.Select(t =>
        {
            var canView = isAdmin || t.ReporterId == user.Id || t.AssigneeId == user.Id;
            return new
            {
                trackingNumber = t.TrackingNumber,
                status = t.Status.ToString(),
                createdAt = t.CreatedAt,
                canView,
                url = canView ? Url.Action(nameof(Details), new { id = t.Id }) : null
            };
        }).ToList();

        return Json(result);
    }

    [HttpGet]
    public IActionResult GetEquipment(int roomId)
    {
        var equipment = _dbContext.Equipment
            .Where(e => e.RoomId == roomId)
            .OrderBy(e => e.Name)
            .Select(e => new { id = e.Id, name = e.Name })
            .ToList();
        return Json(equipment);
    }

    [HttpGet]
    public IActionResult EquipmentByRoom(int roomId) => GetEquipment(roomId);

    public async Task<IActionResult> Map(int? buildingId, int? floorId)
    {
        if (buildingId is int requestedBuildingId)
        {
            if (requestedBuildingId <= 0 || !await _dbContext.Buildings.AnyAsync(b => b.Id == requestedBuildingId))
            {
                return BadRequest();
            }
        }

        if (floorId is int requestedFloorId)
        {
            if (requestedFloorId <= 0) return BadRequest();

            var floorBuildingId = await _dbContext.Floors
                .Where(f => f.Id == requestedFloorId)
                .Select(f => (int?)f.BuildingId)
                .FirstOrDefaultAsync();
            if (floorBuildingId is null) return BadRequest();
            if (buildingId is int parentBuildingId && parentBuildingId != floorBuildingId) return BadRequest();

            buildingId = floorBuildingId;
        }

        var buildings = _lookupCacheService.GetBuildings();
        if (!buildings.Any())
        {
            ViewBag.Buildings = buildings;
            ViewBag.Floors = new List<Floor>();
            ViewBag.Rooms = new List<Room>();
            ViewBag.RoomStatuses = new Dictionary<int, string>();
            ViewBag.EquipmentByRoom = new Dictionary<int, List<Equipment>>();
            ViewBag.OpenEquipmentIds = new HashSet<int>();
            ViewBag.SelectedBuildingId = 0;
            ViewBag.SelectedFloorId = 0;
            ViewBag.RoomDataJson = "[]";
            return View();
        }

        var selectedBuildingId = buildingId ?? buildings.First().Id;
        var floors = _lookupCacheService.GetFloors().Where(f => f.BuildingId == selectedBuildingId).OrderBy(f => f.Name).ToList();
        if (!floors.Any())
        {
            ViewBag.Buildings = buildings;
            ViewBag.Floors = _lookupCacheService.GetFloors();
            ViewBag.SelectedBuildingId = selectedBuildingId;
            ViewBag.SelectedFloorId = 0;
            ViewBag.Rooms = new List<Room>();
            ViewBag.RoomStatuses = new Dictionary<int, string>();
            ViewBag.EquipmentByRoom = new Dictionary<int, List<Equipment>>();
            ViewBag.OpenEquipmentIds = new HashSet<int>();
            ViewBag.RoomDataJson = "[]";
            return View();
        }

        var selectedFloorId = floorId ?? floors.First().Id;
        if (!floors.Any(f => f.Id == selectedFloorId))
        {
            selectedFloorId = floors.First().Id;
        }

        var rooms = _lookupCacheService.GetRooms()
            .Where(r => r.FloorId == selectedFloorId && r.IsActive)
            .OrderBy(r => r.Name)
            .ToList();

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        // Admins can open any ticket; everyone else only tickets they reported or are assigned.
        var canViewAllTickets = User.IsInRole("Admin");

        // One grouped query per floor for the room counts and status flags.
        var roomStats = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.Room != null && t.Room.FloorId == selectedFloorId)
            .Where(t => t.Status != TicketStatus.Closed && t.Status != TicketStatus.InvalidSpam)
            .GroupBy(t => t.RoomId)
            .Select(g => new
            {
                RoomId = g.Key,
                OpenTicketCount = g.Count(),
                HasHighPriority = g.Any(t => t.Priority == TicketPriority.High || t.Priority == TicketPriority.Critical),
                HasInProgress = g.Any(t => t.Status == TicketStatus.InProgress),
                LatestTicketId = g.Max(t => t.Id),
                MyTicketId = g.Max(t => t.ReporterId == user.Id || t.AssigneeId == user.Id ? (int?)t.Id : null)
            })
            .ToListAsync();

        var statsByRoom = roomStats.ToDictionary(s => s.RoomId);

        var statusByRoom = new Dictionary<int, string>();
        foreach (var room in rooms)
        {
            if (!statsByRoom.TryGetValue(room.Id, out var stats))
            {
                statusByRoom[room.Id] = "No open reports";
            }
            else if (stats.HasHighPriority || !stats.HasInProgress)
            {
                statusByRoom[room.Id] = "Unresolved";
            }
            else
            {
                statusByRoom[room.Id] = "In progress";
            }
        }

        var equipmentByRoom = rooms.ToDictionary(r => r.Id, r => _lookupCacheService.GetEquipment().Where(e => e.RoomId == r.Id).OrderBy(e => e.Name).ToList());

        var roomData = rooms.Select(r =>
        {
            statsByRoom.TryGetValue(r.Id, out var stats);
            var viewTicketId = stats is null
                ? null
                : (canViewAllTickets ? stats.LatestTicketId : stats.MyTicketId);

            return new
            {
                id = r.Id,
                name = r.Name,
                status = statusByRoom[r.Id],
                openTicketCount = stats?.OpenTicketCount ?? 0,
                viewTicketUrl = viewTicketId.HasValue
                    ? Url.Action("Details", "Tickets", new { id = viewTicketId.Value })
                    : null,
                equipment = equipmentByRoom[r.Id].Select(e => new { name = e.Name }).ToList()
            };
        }).ToList();

        ViewBag.Buildings = buildings;
        ViewBag.Floors = _lookupCacheService.GetFloors();
        ViewBag.SelectedBuildingId = selectedBuildingId;
        ViewBag.SelectedFloorId = selectedFloorId;
        ViewBag.Rooms = rooms;
        ViewBag.RoomStatuses = statusByRoom;
        ViewBag.EquipmentByRoom = equipmentByRoom;
        ViewBag.RoomDataJson = System.Text.Json.JsonSerializer.Serialize(roomData);

        return View();
    }

    public async Task<IActionResult> Details(int id)
    {
        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
            .Include(t => t.Equipment)
            .Include(t => t.Reporter)
            .Include(t => t.Assignee)
            .Include(t => t.Notes).ThenInclude(n => n.Author)
            .Include(t => t.Comments).ThenInclude(c => c.Author)
            .Include(t => t.StatusHistory).ThenInclude(h => h.ChangedBy)
            .FirstOrDefaultAsync(t => t.Id == id);

        if (ticket is null) return NotFound();

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!CanAccessTicket(ticket, user))
        {
            return Forbid();
        }

        return View(ticket);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateStatus(int id, TicketStatus newStatus, string? note)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ticket = await _dbContext.Tickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return NotFound();

        if (!CanAccessTicket(ticket, user))
        {
            return Forbid();
        }

        var result = await _ticketWorkflowService.ChangeStatusAsync(id, newStatus, user.Id, note);
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
        }
        else
        {
            TempData["Message"] = "Status updated.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmFix(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ticket = await _dbContext.Tickets
            .Include(t => t.Reporter)
            .FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (!CanConfirmOrReject(ticket, user, isAdmin))
        {
            return Forbid();
        }

        if (ticket.Status != TicketStatus.PendingVerification)
        {
            TempData["Error"] = "Ticket is not pending verification.";
            return RedirectToAction(nameof(Details), new { id });
        }

        string? reason = null;
        if (isAdmin)
        {
            reason = Request.Form["reason"].ToString();
            if (string.IsNullOrWhiteSpace(reason))
            {
                TempData["Error"] = "A reason is required.";
                return RedirectToAction(nameof(Details), new { id });
            }
        }

        var result = await _ticketWorkflowService.ConfirmAsync(id, user.Id, isAdmin, reason);
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
        }
        else
        {
            TempData["Message"] = isAdmin ? "Ticket closed by admin." : "Ticket confirmed and closed.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RejectFix(int id, string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A reason is required to reject the fix.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ticket = await _dbContext.Tickets
            .Include(t => t.Reporter)
            .FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return NotFound();

        var isAdmin = User.IsInRole("Admin");
        if (!CanConfirmOrReject(ticket, user, isAdmin))
        {
            return Forbid();
        }

        if (ticket.Status != TicketStatus.PendingVerification)
        {
            TempData["Error"] = "Ticket is not pending verification.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await _ticketWorkflowService.RejectAsync(id, user.Id, reason!, isAdmin);
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
        }
        else
        {
            TempData["Message"] = "Fix rejected; ticket returned to In Progress.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    private bool CanConfirmOrReject(Ticket ticket, ApplicationUser user, bool isAdmin)
    {
        if (isAdmin) return true;
        if (ticket.ReporterId == user.Id && ticket.ReporterId != ticket.AssigneeId) return true;
        return false;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddComment(int id, string? content)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ticket = await _dbContext.Tickets.FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return NotFound();

        if (!CanAccessTicket(ticket, user))
        {
            return Forbid();
        }

        var result = await _ticketWorkflowService.AddCommentAsync(id, user.Id, content ?? string.Empty);
        if (!result.Success)
        {
            TempData["Error"] = result.Error;
        }
        else
        {
            TempData["Message"] = "Comment added.";
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveComment(int id, int commentId)
    {
        if (!User.IsInRole("Admin")) return Forbid();

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ticket = await _dbContext.Tickets.FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return NotFound();

        var comment = await _dbContext.TicketComments.FirstOrDefaultAsync(c => c.Id == commentId && c.TicketId == id);
        if (comment is null) return NotFound();

        _dbContext.TicketComments.Remove(comment);
        await _dbContext.SaveChangesAsync();

        await _auditService.Log(user.Id, "RemoveComment", ticket.Id,
            $"Comment {commentId} removed.", ticket.ReporterId, null, user.Email);

        TempData["Message"] = "Comment removed.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private static string NormalizeSource(string? source)
    {
        return string.Equals(source, "Map", StringComparison.OrdinalIgnoreCase) ? "Map" : "List";
    }

    private bool CanAccessTicket(Ticket ticket, ApplicationUser user)
    {
        if (User.IsInRole("Admin")) return true;
        if (ticket.ReporterId == user.Id) return true;
        if (!string.IsNullOrWhiteSpace(ticket.AssigneeId) && ticket.AssigneeId == user.Id) return true;
        return false;
    }

    public async Task<IActionResult> Assigned(string? status, string? priority)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var query = _dbContext.Tickets
            .AsNoTracking()
            .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
            .Include(t => t.Equipment)
            .Include(t => t.Reporter)
            .Where(t => t.AssigneeId == user.Id)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<TicketStatus>(status, true, out var st))
        {
            query = query.Where(t => t.Status == st);
        }
        if (!string.IsNullOrWhiteSpace(priority) && Enum.TryParse<TicketPriority>(priority, true, out var pr))
        {
            query = query.Where(t => t.Priority == pr);
        }

        var tickets = await query
            .OrderByDescending(t => t.Priority)
            .ThenByDescending(t => t.CreatedAt)
            .ToListAsync();

        ViewBag.Status = status;
        ViewBag.Priority = priority;
        return View(tickets);
    }

    public async Task<IActionResult> Track(string? trackingNumber)
    {
        if (string.IsNullOrWhiteSpace(trackingNumber))
        {
            return RedirectToAction(nameof(MyReports));
        }

        var ticket = await _dbContext.Tickets.FirstOrDefaultAsync(t => t.TrackingNumber == trackingNumber.ToUpperInvariant());
        if (ticket is null)
        {
            TempData["Error"] = "Ticket not found.";
            return RedirectToAction(nameof(MyReports));
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!CanAccessTicket(ticket, user))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Details), new { id = ticket.Id });
    }

    public async Task<IActionResult> MyReports(string? filter)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var openStatuses = new[] { TicketStatus.Pending, TicketStatus.Assigned, TicketStatus.InProgress, TicketStatus.PendingVerification };

        var query = _dbContext.Tickets
            .AsNoTracking()
            .Include(t => t.Room).ThenInclude(r => r!.Floor).ThenInclude(f => f!.Building)
            .Include(t => t.Equipment)
            .Where(t => t.ReporterId == user.Id);

        if (string.Equals(filter, "open", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(t => openStatuses.Contains(t.Status));
        }
        else if (string.Equals(filter, "closed", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(t => t.Status == TicketStatus.Closed || t.Status == TicketStatus.InvalidSpam);
        }

        var tickets = await query.OrderByDescending(t => t.CreatedAt).ToListAsync();

        ViewBag.Filter = string.IsNullOrWhiteSpace(filter) ? "all" : filter.ToLowerInvariant();
        return View(tickets);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(TicketCreateViewModel model)
    {
        var result = await SubmitReportCoreAsync(model);

        switch (result.Outcome)
        {
            case ReportSubmissionOutcome.ValidationFailed:
                LoadCreateViewData();
                return View(model);

            case ReportSubmissionOutcome.Unauthenticated:
                return Challenge();

            case ReportSubmissionOutcome.AlreadySubmitted:
                TempData["Message"] = "This report was already submitted.";
                return RedirectToAction(nameof(Details), new { id = result.ExistingTicketId });

            case ReportSubmissionOutcome.AlreadySubmitting:
                TempData["Error"] = "This report is already being submitted. Please check My Reports.";
                return RedirectToAction(nameof(MyReports));

            case ReportSubmissionOutcome.RateLimited:
                return new ContentResult
                {
                    StatusCode = StatusCodes.Status429TooManyRequests,
                    Content = "You can submit at most 3 reports per hour. Please try again later.",
                    ContentType = "text/plain"
                };

            default:
                TempData["Message"] = $"Report submitted. Tracking: {result.Ticket!.TrackingNumber}";
                return RedirectToAction("Index", "Home");
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitReport(TicketCreateViewModel model)
    {
        var result = await SubmitReportCoreAsync(model);

        switch (result.Outcome)
        {
            case ReportSubmissionOutcome.Unauthenticated:
                return Challenge();

            case ReportSubmissionOutcome.ValidationFailed:
                var errors = ModelState.Values
                    .SelectMany(entry => entry.Errors)
                    .Select(error => error.ErrorMessage)
                    .Where(message => !string.IsNullOrWhiteSpace(message))
                    .Distinct()
                    .ToList();
                TempData["Error"] = errors.Count > 0
                    ? string.Join(" ", errors)
                    : "Please check the report fields and try again.";
                break;

            case ReportSubmissionOutcome.AlreadySubmitted:
                TempData["Message"] = "This report was already submitted.";
                break;

            case ReportSubmissionOutcome.AlreadySubmitting:
                TempData["Error"] = "This report is already being submitted. Please check My Reports.";
                break;

            case ReportSubmissionOutcome.RateLimited:
                TempData["Error"] = "You can submit at most 3 reports per hour. Please try again later.";
                break;

            default:
                TempData["Message"] = $"Report submitted. Tracking: {result.Ticket!.TrackingNumber}";
                break;
        }

        return RedirectToDesignReportPage();
    }

    private async Task<ReportSubmissionResult> SubmitReportCoreAsync(TicketCreateViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.FormToken) || model.FormToken.Length > 64)
        {
            ModelState.AddModelError(string.Empty, "This form expired. Please submit again.");
            model.FormToken = Guid.NewGuid().ToString("N");
        }

        await ValidateLocationAsync(model);
        ValidateUrgency(model);

        if (!ModelState.IsValid)
        {
            return new ReportSubmissionResult(ReportSubmissionOutcome.ValidationFailed);
        }

        var user = await _userManager.GetUserAsync(User);
        if (user is null)
        {
            return new ReportSubmissionResult(ReportSubmissionOutcome.Unauthenticated);
        }

        // If this exact form already created a ticket, show that ticket instead.
        var alreadySubmitted = await _dbContext.ReportSubmissionTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == user.Id && s.Token == model.FormToken);
        if (alreadySubmitted?.TicketId is int firstTicketId)
        {
            return new ReportSubmissionResult(
                ReportSubmissionOutcome.AlreadySubmitted,
                ExistingTicketId: firstTicketId);
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync();

        // Insert the token first. Its unique index is the atomic duplicate gate.
        var submission = new ReportSubmissionToken
        {
            UserId = user.Id,
            Token = model.FormToken
        };
        _dbContext.ReportSubmissionTokens.Add(submission);

        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsDuplicateSubmissionToken(ex))
        {
            await transaction.RollbackAsync();
            return await ResolveExistingSubmissionAsync(user.Id, model.FormToken);
        }

        // Count only the request that actually owns the token.
        if (!_submissionLimiter.TryAcquire(user.Id))
        {
            await transaction.RollbackAsync();
            return new ReportSubmissionResult(ReportSubmissionOutcome.RateLimited);
        }

        var ticket = await _ticketWorkflowService.CreateAsync(model, user);

        submission.TicketId = ticket.Id;
        submission.CompletedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync();
        await transaction.CommitAsync();

        return new ReportSubmissionResult(ReportSubmissionOutcome.Created, Ticket: ticket);
    }

    private IActionResult RedirectToDesignReportPage()
    {
        if (User.IsInRole("Admin"))
        {
            return RedirectToAction("Index", "Report");
        }

        if (User.IsInRole("ITPersonnel"))
        {
            return RedirectToAction("ITReport", "ITReport");
        }

        if (User.IsInRole("MaintenancePersonnel"))
        {
            return RedirectToAction("MaintenanceReport", "MaintenanceReport");
        }

        if (User.IsInRole("Teacher"))
        {
            return RedirectToAction("TeacherReport", "TeacherReport");
        }

        return RedirectToAction("StudentReport", "StudentReport");
    }

    private IActionResult RedirectToDesignReportPage(int? buildingId, int? floorId, int? roomId, string? source)
    {
        var routeValues = new
        {
            buildingId,
            floorId,
            roomId,
            source = NormalizeSource(source)
        };

        if (User.IsInRole("Admin"))
        {
            return RedirectToAction("Index", "Report", routeValues);
        }

        if (User.IsInRole("ITPersonnel"))
        {
            return RedirectToAction("ITReport", "ITReport", routeValues);
        }

        if (User.IsInRole("MaintenancePersonnel"))
        {
            return RedirectToAction("MaintenanceReport", "MaintenanceReport", routeValues);
        }

        if (User.IsInRole("Teacher"))
        {
            return RedirectToAction("TeacherReport", "TeacherReport", routeValues);
        }

        return RedirectToAction("StudentReport", "StudentReport", routeValues);
    }

    private void ValidateUrgency(TicketCreateViewModel model)
    {
        if (!PriorityService.TryParseUrgency(model.Urgency, out var urgency))
        {
            ModelState.AddModelError(nameof(model.Urgency), "Urgency must be Low, Medium, or High.");
            return;
        }

        model.Urgency = urgency.ToString();

        if (urgency != TicketPriority.High)
        {
            model.UrgencyReason = null;
            return;
        }

        if (!PriorityService.IsValidUrgencyReason(model.UrgencyReason))
        {
            ModelState.AddModelError(nameof(model.UrgencyReason),
                "High urgency requires a reason of 10 to 200 characters without angle brackets or control characters.");
            return;
        }

        model.UrgencyReason = PriorityService.CleanUrgencyReason(model.UrgencyReason);
    }

    private async Task ValidateLocationAsync(TicketCreateViewModel model)
    {
        if (model.BuildingId <= 0 || model.FloorId <= 0 || model.RoomId <= 0)
        {
            // The range attributes already report missing IDs.
            return;
        }

        var room = await _dbContext.Rooms
            .AsNoTracking()
            .Where(r => r.Id == model.RoomId && r.IsActive)
            .Select(r => new
            {
                r.FloorId,
                BuildingId = r.Floor != null ? (int?)r.Floor.BuildingId : null
            })
            .FirstOrDefaultAsync();

        if (room is null)
        {
            ModelState.AddModelError(nameof(model.RoomId), "Select an active room.");
            return;
        }

        if (room.FloorId != model.FloorId)
        {
            ModelState.AddModelError(nameof(model.FloorId), "The selected floor does not match the room.");
        }

        if (room.BuildingId is null || room.BuildingId != model.BuildingId)
        {
            ModelState.AddModelError(nameof(model.BuildingId), "The selected building does not match the room.");
        }

        var realEquipmentId = model.EquipmentId is > 0 ? model.EquipmentId : null;
        var cleanedOtherName = EquipmentKey.CleanOtherName(model.OtherEquipmentName);
        var hasOtherName = cleanedOtherName.Length > 0;

        if (model.IsOtherEquipment && realEquipmentId is not null)
        {
            ModelState.AddModelError(nameof(model.EquipmentId),
                "Choose either a listed equipment item or Other (specify), not both.");
            return;
        }

        if (!model.IsOtherEquipment && realEquipmentId is null && hasOtherName)
        {
            ModelState.AddModelError(nameof(model.EquipmentId),
                "Select Other (specify) to enter a different equipment name.");
            return;
        }

        if (realEquipmentId is int equipmentId)
        {
            if (hasOtherName)
            {
                ModelState.AddModelError(nameof(model.EquipmentId),
                    "Choose either a listed equipment item or Other (specify), not both.");
                return;
            }

            var equipmentBelongsToRoom = await _dbContext.Equipment
                .AsNoTracking()
                .AnyAsync(e => e.Id == equipmentId && e.RoomId == model.RoomId);
            if (!equipmentBelongsToRoom)
            {
                ModelState.AddModelError(nameof(model.EquipmentId),
                    "Select equipment that belongs to the selected room.");
            }

            model.EquipmentId = equipmentId;
            model.IsOtherEquipment = false;
            model.OtherEquipmentName = null;
            return;
        }

        if (!model.IsOtherEquipment)
        {
            ModelState.AddModelError(nameof(model.EquipmentId),
                "Select equipment or choose Other (specify).");
            return;
        }

        if (!EquipmentKey.IsValidOtherName(cleanedOtherName))
        {
            ModelState.AddModelError(nameof(model.OtherEquipmentName),
                "Enter an Other equipment name of 3 to 60 characters using letters, numbers, spaces, and common punctuation.");
            return;
        }

        var normalizedOtherName = EquipmentKey.NormalizeOtherName(cleanedOtherName);
        var roomEquipmentNames = await _dbContext.Equipment
            .AsNoTracking()
            .Where(e => e.RoomId == model.RoomId)
            .Select(e => e.Name)
            .ToListAsync();

        if (roomEquipmentNames.Any(name => EquipmentKey.NormalizeOtherName(name) == normalizedOtherName))
        {
            ModelState.AddModelError(nameof(model.OtherEquipmentName),
                "This equipment already exists in the room. Select it from the list instead.");
            return;
        }

        model.EquipmentId = null;
        model.IsOtherEquipment = true;
        model.OtherEquipmentName = cleanedOtherName;
    }

    private static bool IsDuplicateSubmissionToken(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException sqlite
            && (sqlite.SqliteErrorCode == 19 || sqlite.SqliteErrorCode == 5);
    }

    private async Task<ReportSubmissionResult> ResolveExistingSubmissionAsync(string userId, string token)
    {
        // A concurrent duplicate may still be finishing. Give it a moment.
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                _dbContext.ChangeTracker.Clear();
                var existing = await _dbContext.ReportSubmissionTokens
                    .AsNoTracking()
                    .FirstOrDefaultAsync(s => s.UserId == userId && s.Token == token);

                if (existing?.TicketId is int ticketId)
                {
                    return new ReportSubmissionResult(
                        ReportSubmissionOutcome.AlreadySubmitted,
                        ExistingTicketId: ticketId);
                }
            }
            catch (SqliteException)
            {
                // The first request still has the database locked; retry shortly.
            }

            await Task.Delay(100);
        }

        return new ReportSubmissionResult(ReportSubmissionOutcome.AlreadySubmitting);
    }

    private enum ReportSubmissionOutcome
    {
        ValidationFailed,
        Unauthenticated,
        AlreadySubmitted,
        AlreadySubmitting,
        RateLimited,
        Created
    }

    private sealed record ReportSubmissionResult(
        ReportSubmissionOutcome Outcome,
        Ticket? Ticket = null,
        int? ExistingTicketId = null);
}
