using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Services;

public class TicketWorkflowService(ApplicationDbContext dbContext, TrackingNumberGenerator trackingNumberGenerator, RoutingService routingService, PriorityService priorityService, AuditService auditService, NotificationService notificationService, UserManager<ApplicationUser> userManager)
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly TrackingNumberGenerator _trackingNumberGenerator = trackingNumberGenerator;
    private readonly RoutingService _routingService = routingService;
    private readonly PriorityService _priorityService = priorityService;
    private readonly AuditService _auditService = auditService;
    private readonly NotificationService _notificationService = notificationService;
    private readonly UserManager<ApplicationUser> _userManager = userManager;

    // Single source of truth for allowed status transitions.
    private static readonly Dictionary<TicketStatus, TicketStatus[]> AllowedTransitions = new()
    {
        [TicketStatus.Pending] = new[] { TicketStatus.Assigned, TicketStatus.InvalidSpam },
        [TicketStatus.Assigned] = new[] { TicketStatus.InProgress, TicketStatus.InvalidSpam },
        [TicketStatus.InProgress] = new[] { TicketStatus.PendingVerification, TicketStatus.InvalidSpam },
        [TicketStatus.PendingVerification] = new[] { TicketStatus.Closed, TicketStatus.InProgress, TicketStatus.InvalidSpam },
        [TicketStatus.Closed] = Array.Empty<TicketStatus>(),
        [TicketStatus.InvalidSpam] = Array.Empty<TicketStatus>()
    };

    public static bool IsTransitionAllowed(TicketStatus from, TicketStatus to)
        => AllowedTransitions.TryGetValue(from, out var allowed) && allowed.Contains(to);

    public static IReadOnlyList<TicketStatus> GetAllowedNextStatuses(TicketStatus from)
        => AllowedTransitions.TryGetValue(from, out var allowed) ? allowed : Array.Empty<TicketStatus>();

    public async Task<Ticket> CreateAsync(TicketCreateViewModel model, ApplicationUser reporter)
    {
        if (!PriorityService.TryParseUrgency(model.Urgency, out var suggestedPriority))
        {
            throw new ArgumentException("Urgency must be Low, Medium, or High.", nameof(model));
        }

        if (suggestedPriority == TicketPriority.High
            && !PriorityService.IsValidUrgencyReason(model.UrgencyReason))
        {
            throw new ArgumentException("High urgency requires a reason of 10 to 200 characters.", nameof(model));
        }

        var isOtherEquipment = model.IsOtherEquipment;
        var otherEquipmentName = isOtherEquipment ? EquipmentKey.CleanOtherName(model.OtherEquipmentName) : null;
        var urgencyReason = suggestedPriority == TicketPriority.High
            ? PriorityService.CleanUrgencyReason(model.UrgencyReason)
            : null;

        var ticket = new Ticket
        {
            TrackingNumber = _trackingNumberGenerator.Generate(),
            Category = model.Category,
            RoomId = model.RoomId,
            EquipmentId = isOtherEquipment ? null : model.EquipmentId,
            OtherEquipmentName = otherEquipmentName,
            OtherEquipmentNameNormalized = isOtherEquipment
                ? EquipmentKey.NormalizeOtherName(otherEquipmentName)
                : null,
            Description = model.Description,
            ReporterId = reporter.Id,
            Status = TicketStatus.Pending,
            Source = NormalizeSource(model.Source),
            SuggestedPriority = suggestedPriority,
            SuggestedPriorityReason = urgencyReason,
            NeedsReview = suggestedPriority == TicketPriority.High
        };

        ticket.Priority = await _priorityService.CalculateAsync(ticket);

        await AddTicketWithUniqueTrackingNumberAsync(ticket);

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.Pending,
            ChangedByUserId = reporter.Id,
            ChangedAt = DateTime.UtcNow
        });
        await _dbContext.SaveChangesAsync();

        await _routingService.AssignAsync(ticket);

        // Auto-routing is the only place Pending -> Assigned happens on create.
        if (ticket.AssigneeId is not null && IsTransitionAllowed(ticket.Status, TicketStatus.Assigned))
        {
            var oldStatus = ticket.Status;
            ticket.Status = TicketStatus.Assigned;
            _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
            {
                TicketId = ticket.Id,
                Status = TicketStatus.Assigned,
                ChangedByUserId = reporter.Id,
                ChangedAt = DateTime.UtcNow
            });
            await _dbContext.SaveChangesAsync();

            await _auditService.Log(reporter.Id, "StatusChange", ticket.Id,
                $"Ticket {ticket.TrackingNumber}: {oldStatus} -> {TicketStatus.Assigned} (auto-routing).",
                ticket.ReporterId, reporter.Email, reporter.Email);
        }

        // Re-check priority rule for this room/equipment key (may raise affected tickets).
        await _priorityService.RecheckAsync(ticket.RoomId, EquipmentKey.FromTicket(ticket));
        var reviewText = ticket.NeedsReview ? " High urgency; needs review." : string.Empty;
        await _auditService.Log(reporter.Id, "Create", ticket.Id,
            $"Ticket {ticket.TrackingNumber} created. Suggested {ticket.SuggestedPriority}; priority {ticket.Priority}.{reviewText}",
            reporter.Id, reporter.Email, reporter.Email);

        var admins = await _userManager.GetUsersInRoleAsync("Admin");
        var adminMessage = ticket.NeedsReview
            ? $"New report {ticket.TrackingNumber} submitted. High urgency; needs review."
            : $"New report {ticket.TrackingNumber} submitted.";
        foreach (var admin in admins)
        {
            if (admin.Id == reporter.Id) continue;
            await _notificationService.NotifyAsync(admin.Id, ticket.Id, ticket.TrackingNumber,
                adminMessage, $"/Tickets/Details/{ticket.Id}");
        }
        return ticket;
    }

    public async Task<(bool Success, string? Error)> AssignTicketAsync(int ticketId, string? assigneeId, string actorId, string? actorName)
    {
        var ticket = await _dbContext.Tickets.FindAsync(ticketId);
        if (ticket is null)
        {
            return (false, "Ticket not found.");
        }

        var previousAssigneeId = ticket.AssigneeId;
        ticket.AssigneeId = string.IsNullOrWhiteSpace(assigneeId) ? null : assigneeId;

        var oldStatus = ticket.Status;
        var statusChanged = false;

        // Assignment only changes status when the rules allow Pending -> Assigned.
        if (!string.IsNullOrWhiteSpace(assigneeId) && IsTransitionAllowed(ticket.Status, TicketStatus.Assigned))
        {
            ticket.Status = TicketStatus.Assigned;
            _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
            {
                TicketId = ticket.Id,
                Status = TicketStatus.Assigned,
                ChangedByUserId = actorId,
                ChangedAt = DateTime.UtcNow
            });
            statusChanged = true;
        }

        await _dbContext.SaveChangesAsync();

        var assignee = string.IsNullOrWhiteSpace(assigneeId) ? null : await _userManager.FindByIdAsync(assigneeId);
        await _auditService.Log(actorId, "Assign", ticket.Id,
            $"Ticket {ticket.TrackingNumber} reassigned from {previousAssigneeId ?? "unassigned"} to {assignee?.Email ?? "unassigned"}.",
            ticket.ReporterId, null, actorName);

        if (statusChanged)
        {
            await _auditService.Log(actorId, "StatusChange", ticket.Id,
                $"Ticket {ticket.TrackingNumber}: {oldStatus} -> {TicketStatus.Assigned} (assignment).",
                ticket.ReporterId, null, actorName);
            await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
                $"Ticket {ticket.TrackingNumber} status changed to {TicketStatus.Assigned}.", $"/Tickets/Details/{ticket.Id}");
        }

        await NotifyAssignmentAsync(ticket, assignee, previousAssigneeId, actorId);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> ChangeStatusAsync(int ticketId, TicketStatus newStatus, string userId, string? note)
    {
        var ticket = await _dbContext.Tickets.FindAsync(ticketId);
        if (ticket is null)
        {
            await _auditService.Log(userId, "StatusChangeBlocked", null,
                $"Ticket #{ticketId}: blocked status change to {newStatus}. Ticket not found.");
            return (false, "Ticket not found.");
        }

        // Closing, rejecting and marking invalid have dedicated actions.
        if (newStatus == TicketStatus.Closed)
        {
            return await DenyStatusChangeAsync(ticket, userId, newStatus,
                "Use the verify action to close a ticket.");
        }

        if (newStatus == TicketStatus.InvalidSpam)
        {
            return await DenyStatusChangeAsync(ticket, userId, newStatus,
                "Use the mark invalid action.");
        }

        if (ticket.Status == TicketStatus.PendingVerification && newStatus == TicketStatus.InProgress)
        {
            return await DenyStatusChangeAsync(ticket, userId, newStatus,
                "Use the reject action to return a ticket to In Progress.");
        }

        if (!IsTransitionAllowed(ticket.Status, newStatus))
        {
            return await DenyStatusChangeAsync(ticket, userId, newStatus,
                $"Cannot move from {ticket.Status} to {newStatus}.");
        }

        var oldStatus = ticket.Status;
        ticket.Status = newStatus;

        if (newStatus == TicketStatus.PendingVerification)
        {
            ticket.VerificationStartedAt = DateTime.UtcNow;
        }
        else if (newStatus == TicketStatus.InProgress)
        {
            ticket.VerificationStartedAt = null;
        }

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = newStatus,
            ChangedByUserId = userId,
            ChangedAt = DateTime.UtcNow
        });

        if (!string.IsNullOrWhiteSpace(note))
        {
            _dbContext.TicketNotes.Add(new TicketNote
            {
                TicketId = ticket.Id,
                AuthorId = userId,
                Note = note.Trim()
            });
        }

        await _auditService.Log(userId, "StatusChange", ticket.Id,
            $"Ticket {ticket.TrackingNumber}: {oldStatus} -> {newStatus}. {note}".Trim(),
            ticket.ReporterId, null, null);

        if (userId != ticket.ReporterId)
        {
            await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
                $"Ticket {ticket.TrackingNumber} status changed to {newStatus}.", $"/Tickets/Details/{ticket.Id}");
        }
        return (true, null);
    }

    private async Task<(bool Success, string? Error)> DenyStatusChangeAsync(
        Ticket ticket, string userId, TicketStatus newStatus, string error)
    {
        await _auditService.Log(userId, "StatusChangeBlocked", ticket.Id,
            $"Ticket {ticket.TrackingNumber}: blocked status change {ticket.Status} -> {newStatus}. {error}",
            ticket.ReporterId, null, null);
        return (false, error);
    }

    public async Task<(bool Success, string? Error)> ConfirmAsync(int ticketId, string userId, bool isAdmin, string? reason)
    {
        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return (false, "Ticket not found.");

        if (!IsTransitionAllowed(ticket.Status, TicketStatus.Closed))
        {
            return (false, "Ticket is not pending verification.");
        }

        if (isAdmin && string.IsNullOrWhiteSpace(reason))
        {
            return (false, "A reason is required.");
        }

        var now = DateTime.UtcNow;

        // Only one request can move PendingVerification -> Closed.
        var affected = await _dbContext.Tickets
            .Where(t => t.Id == ticketId && t.Status == TicketStatus.PendingVerification)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Status, TicketStatus.Closed)
                .SetProperty(t => t.ClosureType, isAdmin ? TicketClosureType.ClosedByAdmin : TicketClosureType.Confirmed)
                .SetProperty(t => t.ClosedAt, now));

        if (affected == 0)
        {
            var currentStatus = await _dbContext.Tickets
                .AsNoTracking()
                .Where(t => t.Id == ticketId)
                .Select(t => (TicketStatus?)t.Status)
                .FirstOrDefaultAsync();

            return (false, currentStatus == TicketStatus.Closed
                ? "This ticket was already closed."
                : "This ticket is no longer pending verification.");
        }

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.Closed,
            ChangedByUserId = userId,
            ChangedAt = now
        });

        if (!string.IsNullOrWhiteSpace(reason))
        {
            _dbContext.TicketNotes.Add(new TicketNote
            {
                TicketId = ticket.Id,
                AuthorId = userId,
                Note = reason!.Trim()
            });
        }

        await _dbContext.SaveChangesAsync();

        await _auditService.Log(userId, isAdmin ? "ConfirmByAdmin" : "ConfirmFix", ticket.Id,
            $"Ticket {ticket.TrackingNumber} confirmed and closed.",
            ticket.ReporterId, null, null);

        if (userId != ticket.ReporterId)
        {
            await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
                $"Ticket {ticket.TrackingNumber} was closed.", $"/Tickets/Details/{ticket.Id}");
        }
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> RejectAsync(int ticketId, string userId, string reason, bool isAdmin)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return (false, "A reason is required to reject the fix.");
        }

        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return (false, "Ticket not found.");

        if (!IsTransitionAllowed(ticket.Status, TicketStatus.InProgress))
        {
            return (false, ticket.Status == TicketStatus.Closed
                ? "This ticket was already closed."
                : "Ticket is not pending verification.");
        }

        var now = DateTime.UtcNow;

        // Only one request can move PendingVerification -> InProgress.
        var affected = await _dbContext.Tickets
            .Where(t => t.Id == ticketId && t.Status == TicketStatus.PendingVerification)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Status, TicketStatus.InProgress)
                .SetProperty(t => t.VerificationStartedAt, (DateTime?)null)
                .SetProperty(t => t.RejectReason, reason.Trim()));

        if (affected == 0)
        {
            var currentStatus = await _dbContext.Tickets
                .AsNoTracking()
                .Where(t => t.Id == ticketId)
                .Select(t => (TicketStatus?)t.Status)
                .FirstOrDefaultAsync();

            return (false, currentStatus == TicketStatus.Closed
                ? "This ticket was already closed."
                : "This ticket is no longer pending verification.");
        }

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.InProgress,
            ChangedByUserId = userId,
            ChangedAt = now
        });

        _dbContext.TicketNotes.Add(new TicketNote
        {
            TicketId = ticket.Id,
            AuthorId = userId,
            Note = $"Rejected fix: {reason.Trim()}"
        });

        _dbContext.TicketComments.Add(new TicketComment
        {
            TicketId = ticket.Id,
            AuthorId = userId,
            AuthorRole = isAdmin ? "Admin" : "Reporter",
            Content = $"Rejected fix: {reason.Trim()}",
            CreatedAt = now
        });

        await _dbContext.SaveChangesAsync();

        await _auditService.Log(userId, isAdmin ? "RejectByAdmin" : "RejectFix", ticket.Id,
            $"Ticket {ticket.TrackingNumber} rejected. Reason: {reason.Trim()}",
            ticket.ReporterId, null, null);

        await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
            $"Ticket {ticket.TrackingNumber} was rejected and returned to In Progress.", $"/Tickets/Details/{ticket.Id}");
        if (!string.IsNullOrWhiteSpace(ticket.AssigneeId) && ticket.AssigneeId != userId)
        {
            await _notificationService.NotifyAsync(ticket.AssigneeId, ticket.Id, ticket.TrackingNumber,
                $"Ticket {ticket.TrackingNumber} was rejected. Reason: {reason.Trim()}", $"/Tickets/Details/{ticket.Id}");
        }
        return (true, null);
    }

    // Admin-only: mark a report as invalid/spam. The reason is required, is
    // stored as a note and in the audit log, and an admin cannot mark their own
    // report. Closed tickets and already-invalid tickets cannot be changed.
    public async Task<(bool Success, string? Error)> MarkInvalidAsync(int ticketId, string userId, bool isAdmin, string? reason, string? actorName)
    {
        if (!isAdmin)
        {
            return await DenyMarkInvalidAsync(null, ticketId, userId,
                "Only admins can mark a ticket invalid/spam.", reason, actorName);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return await DenyMarkInvalidAsync(null, ticketId, userId,
                "A reason is required to mark a ticket invalid/spam.", reason, actorName);
        }

        var ticket = await _dbContext.Tickets.FindAsync(ticketId);
        if (ticket is null)
        {
            return await DenyMarkInvalidAsync(null, ticketId, userId,
                "Ticket not found.", reason, actorName);
        }

        if (string.Equals(ticket.ReporterId, userId, StringComparison.Ordinal))
        {
            return await DenyMarkInvalidAsync(ticket, ticketId, userId,
                "You cannot mark your own report invalid/spam.", reason, actorName);
        }

        if (!IsTransitionAllowed(ticket.Status, TicketStatus.InvalidSpam))
        {
            return await DenyMarkInvalidAsync(ticket, ticketId, userId,
                "Closed tickets and already-invalid tickets cannot be marked invalid/spam.", reason, actorName);
        }

        var oldStatus = ticket.Status;
        ticket.Status = TicketStatus.InvalidSpam;

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.InvalidSpam,
            ChangedByUserId = userId,
            ChangedAt = DateTime.UtcNow
        });

        // Store the reason on the ticket as a note for visibility.
        _dbContext.TicketNotes.Add(new TicketNote
        {
            TicketId = ticket.Id,
            AuthorId = userId,
            Note = $"Marked invalid/spam: {reason.Trim()}"
        });

        await _dbContext.SaveChangesAsync();

        await _auditService.Log(userId, "MarkInvalid", ticket.Id,
            $"Ticket {ticket.TrackingNumber}: {oldStatus} -> InvalidSpam. Reason: {reason.Trim()}.",
            ticket.ReporterId, null, actorName);

        if (userId != ticket.ReporterId)
        {
            await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
                $"Ticket {ticket.TrackingNumber} was marked invalid/spam.", $"/Tickets/Details/{ticket.Id}");
        }

        return (true, null);
    }

    private async Task<(bool Success, string? Error)> DenyMarkInvalidAsync(
        Ticket? ticket, int ticketId, string userId, string error, string? reason, string? actorName)
    {
        var ticketLabel = ticket is null ? $"#{ticketId}" : ticket.TrackingNumber;
        var oldStatus = ticket is null ? "unknown" : ticket.Status.ToString();
        var reasonText = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" Reason: {reason.Trim()}.";

        await _auditService.Log(userId, "MarkInvalidBlocked", ticket?.Id,
            $"Ticket {ticketLabel}: blocked mark invalid ({oldStatus} -> InvalidSpam). {error}{reasonText}",
            ticket?.ReporterId, null, actorName);
        return (false, error);
    }

    public async Task<(bool Success, string? Error)> AddCommentAsync(int ticketId, string userId, string content)
    {
        var ticket = await _dbContext.Tickets.FindAsync(ticketId);
        if (ticket is null) return (false, "Ticket not found.");

        if (ticket.Status == TicketStatus.Closed || ticket.Status == TicketStatus.InvalidSpam)
        {
            return (false, "Comments are read-only for this ticket.");
        }

        if (string.IsNullOrWhiteSpace(content) || content.Trim().Length > 2000)
        {
            return (false, "A comment is required and must be 2000 characters or fewer.");
        }

        var user = await _userManager.FindByIdAsync(userId);
        if (user is null) return (false, "User not found.");

        var roles = await _userManager.GetRolesAsync(user);
        _dbContext.TicketComments.Add(new TicketComment
        {
            TicketId = ticket.Id,
            AuthorId = user.Id,
            AuthorRole = roles.FirstOrDefault() ?? "User",
            Content = content.Trim(),
            CreatedAt = DateTime.UtcNow
        });

        await _dbContext.SaveChangesAsync();

        var recipients = new HashSet<string>();
        if (ticket.ReporterId != user.Id) recipients.Add(ticket.ReporterId);
        if (!string.IsNullOrWhiteSpace(ticket.AssigneeId) && ticket.AssigneeId != user.Id) recipients.Add(ticket.AssigneeId!);

        foreach (var recipientId in recipients)
        {
            await _notificationService.NotifyAsync(recipientId, ticket.Id, ticket.TrackingNumber,
                $"New comment on ticket {ticket.TrackingNumber}.", $"/Tickets/Details/{ticket.Id}");
        }

        return (true, null);
    }

    public async Task NotifyAssignmentAsync(Ticket ticket, ApplicationUser? assignee, string? previousAssigneeId, string? actorId)
    {
        if (assignee is null) return;
        if (assignee.Id == actorId) return;

        await _notificationService.NotifyAsync(assignee.Id, ticket.Id, ticket.TrackingNumber,
            $"Ticket {ticket.TrackingNumber} was assigned to you.", $"/Tickets/Details/{ticket.Id}");
    }

    public async Task<(bool Success, string? Error)> ChangePriorityAsync(int ticketId, TicketPriority newPriority, string userId, bool isAdmin, string? adminName)
    {
        if (!isAdmin)
        {
            return (false, "Only admins can change priority.");
        }

        // Manual priority is limited to Low, Medium and High.
        if (!PriorityService.IsManualPriorityAllowed(newPriority))
        {
            return (false, "Priority must be Low, Medium, or High.");
        }

        var ticket = await _dbContext.Tickets.FindAsync(ticketId);
        if (ticket is null)
        {
            return (false, "Ticket not found.");
        }

        var changed = await _priorityService.ChangeManualAsync(ticket, newPriority, userId, adminName);
        if (!changed)
        {
            return (false, "Priority must be Low, Medium, or High.");
        }

        return (true, null);
    }

    private async Task AddTicketWithUniqueTrackingNumberAsync(Ticket ticket)
    {
        const int maxAttempts = 5;

        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            _dbContext.Tickets.Add(ticket);

            try
            {
                await _dbContext.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException ex) when (IsTrackingNumberCollision(ex))
            {
                // The unique index rejected this number. Try a new one.
                _dbContext.Entry(ticket).State = EntityState.Detached;
                ticket.TrackingNumber = _trackingNumberGenerator.Generate();
            }
        }

        throw new InvalidOperationException("Could not create a ticket with a unique tracking number.");
    }

    private static bool IsTrackingNumberCollision(DbUpdateException ex)
    {
        return ex.InnerException is SqliteException sqlite
            && sqlite.SqliteErrorCode == 19
            && sqlite.Message.Contains("Tickets.TrackingNumber", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeSource(string? source)
    {
        return string.Equals(source, "Map", StringComparison.OrdinalIgnoreCase) ? "Map" : "List";
    }

    public async Task AutoCloseAsync(int ticketId)
    {
        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null || !IsTransitionAllowed(ticket.Status, TicketStatus.Closed)) return;

        var now = DateTime.UtcNow;

        // If a reporter confirmed or rejected first, this quietly does nothing.
        var affected = await _dbContext.Tickets
            .Where(t => t.Id == ticketId && t.Status == TicketStatus.PendingVerification)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Status, TicketStatus.Closed)
                .SetProperty(t => t.ClosureType, TicketClosureType.AutoClosed)
                .SetProperty(t => t.ClosedAt, now));

        if (affected == 0) return;

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.Closed,
            ChangedByUserId = null,
            ChangedAt = now
        });

        await _dbContext.SaveChangesAsync();

        await _auditService.Log(null, "AutoClose", ticket.Id,
            $"Ticket {ticket.TrackingNumber} auto-closed after time limit.",
            ticket.ReporterId, null, "System");

        await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
            $"Ticket {ticket.TrackingNumber} was auto-closed.", $"/Tickets/Details/{ticket.Id}");
    }
}