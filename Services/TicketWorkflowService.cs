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

    // Process-wide lock. This protects a single app instance only; multiple
    // instances would still need a database-level serialization strategy.
    private static readonly SemaphoreSlim AssignmentLock = new(1, 1);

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

        await TryAutoAssignTicketAsync(ticket.Id);
        await _dbContext.Entry(ticket).ReloadAsync();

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

    public async Task<(bool Success, string? Error)> AssignTicketAsync(
        int ticketId,
        string? assigneeId,
        string actorId,
        string? actorName,
        bool confirmOverride = false)
    {
        if (string.IsNullOrWhiteSpace(assigneeId))
        {
            return (false, "Select a person to assign.");
        }

        TicketCategory? categoryToSweep = null;
        string? error = null;
        var success = false;

        await AssignmentLock.WaitAsync();
        try
        {
            var ownsTransaction = _dbContext.Database.CurrentTransaction is null;
            await using var transaction = ownsTransaction
                ? await _dbContext.Database.BeginTransactionAsync()
                : null;

            try
            {
                var ticket = await _dbContext.Tickets.FindAsync(ticketId);
                if (ticket is null)
                {
                    error = "Ticket not found.";
                }
                else
                {
                    var assignee = await _userManager.FindByIdAsync(assigneeId);
                    var role = RoutingService.GetRoleForCategory(ticket.Category);

                    if (assignee is null)
                    {
                        error = "Assignee not found.";
                    }
                    else if (assignee.Id == ticket.ReporterId)
                    {
                        error = "A reporter cannot be assigned to their own ticket.";
                    }
                    else if (assignee.IsDeactivated)
                    {
                        error = "A deactivated person cannot be assigned.";
                    }
                    else if (SuspensionPolicy.IsSuspended(assignee, DateTimeOffset.UtcNow))
                    {
                        error = "A suspended person cannot be assigned.";
                    }
                    else if (!await _userManager.IsInRoleAsync(assignee, role))
                    {
                        error = $"This ticket requires {role}.";
                    }
                    else
                    {
                        var maxOpen = _routingService.GetEffectiveMaxOpenTickets(assignee);
                        var openCount = await _routingService.GetOpenCountAsync(assignee.Id, ticket.Id);
                        var availabilityBlocked = assignee.Availability != PersonnelAvailability.Available;
                        var capacityBlocked = openCount >= maxOpen;

                        if ((availabilityBlocked || capacityBlocked) && !confirmOverride)
                        {
                            var reasons = new List<string>();
                            if (availabilityBlocked) reasons.Add($"availability is {assignee.Availability}");
                            if (capacityBlocked) reasons.Add($"open tickets are {openCount}/{maxOpen}");
                            error = $"Assignment needs confirmation: {string.Join("; ", reasons)}.";
                        }
                        else
                        {
                            var previousAssigneeId = ticket.AssigneeId;
                            var oldStatus = ticket.Status;
                            var statusChanged = false;

                            ticket.AssigneeId = assignee.Id;
                            ticket.NeedsAssignment = false;

                            if (IsTransitionAllowed(ticket.Status, TicketStatus.Assigned))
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

                            var now = DateTime.UtcNow;
                            await _dbContext.Users
                                .Where(user => user.Id == assignee.Id)
                                .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.LastAssignedAt, now));
                            assignee.LastAssignedAt = now;

                            var overrideText = availabilityBlocked || capacityBlocked
                                ? $" Confirmed manual override: availability {assignee.Availability}, open tickets {openCount}/{maxOpen}."
                                : string.Empty;
                            await _auditService.Log(actorId, "Assign", ticket.Id,
                                $"Ticket {ticket.TrackingNumber} reassigned from {previousAssigneeId ?? "unassigned"} to {assignee.Email}.{overrideText}",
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
                            categoryToSweep = ticket.Category;
                            success = true;
                        }
                    }
                }

                if (ownsTransaction)
                {
                    await transaction!.CommitAsync();
                }
            }
            catch
            {
                if (ownsTransaction)
                {
                    await transaction!.RollbackAsync();
                }
                throw;
            }
        }
        finally
        {
            AssignmentLock.Release();
        }

        if (categoryToSweep.HasValue)
        {
            await SweepAsync(categoryToSweep);
        }

        return (success, error);
    }

    public async Task<bool> TryAutoAssignTicketAsync(int ticketId)
    {
        await AssignmentLock.WaitAsync();
        try
        {
            var ownsTransaction = _dbContext.Database.CurrentTransaction is null;
            await using var transaction = ownsTransaction
                ? await _dbContext.Database.BeginTransactionAsync()
                : null;

            try
            {
                var ticket = await _dbContext.Tickets
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id == ticketId);

                if (ticket is null || ticket.AssigneeId is not null || ticket.Status != TicketStatus.Pending)
                {
                    if (ownsTransaction) await transaction!.CommitAsync();
                    return false;
                }

                for (var attempt = 0; attempt < 2; attempt++)
                {
                    var candidate = await _routingService.SelectCandidateAsync(ticket);
                    if (candidate is null)
                    {
                        var flagged = await _dbContext.Tickets
                            .Where(t => t.Id == ticketId && t.AssigneeId == null && t.Status == TicketStatus.Pending)
                            .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.NeedsAssignment, true));

                        if (flagged > 0 && !ticket.NeedsAssignment)
                        {
                            await _notificationService.NotifyAdminsAsync(ticket.Id, ticket.TrackingNumber,
                                $"Ticket {ticket.TrackingNumber} needs assignment.", "/Admin/Tickets?needsAssignment=true");
                        }

                        if (ownsTransaction) await transaction!.CommitAsync();
                        return false;
                    }

                    var now = DateTime.UtcNow;
                    var affected = await _dbContext.Tickets
                        .Where(t => t.Id == ticketId
                            && t.AssigneeId == null
                            && t.Status == TicketStatus.Pending)
                        .ExecuteUpdateAsync(setters => setters
                            .SetProperty(t => t.AssigneeId, candidate.User.Id)
                            .SetProperty(t => t.Status, TicketStatus.Assigned)
                            .SetProperty(t => t.NeedsAssignment, false));

                    if (affected == 0)
                    {
                        var current = await _dbContext.Tickets.AsNoTracking()
                            .Where(t => t.Id == ticketId)
                            .Select(t => new { t.AssigneeId, t.Status })
                            .FirstOrDefaultAsync();
                        if (current is not null && current.AssigneeId is not null)
                        {
                            if (ownsTransaction) await transaction!.CommitAsync();
                            return false;
                        }
                        continue;
                    }

                    await _dbContext.Users
                        .Where(user => user.Id == candidate.User.Id)
                        .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.LastAssignedAt, now));
                    candidate.User.LastAssignedAt = now;

                    _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
                    {
                        TicketId = ticket.Id,
                        Status = TicketStatus.Assigned,
                        ChangedByUserId = ticket.ReporterId,
                        ChangedAt = now
                    });
                    await _dbContext.SaveChangesAsync();

                    var role = RoutingService.GetRoleForCategory(ticket.Category);
                    await _auditService.Log(null, "AutoAssign", ticket.Id,
                        $"Ticket {ticket.TrackingNumber} auto-assigned to {candidate.User.Email} " +
                        $"(automatic: {role}, fewest open tickets {candidate.OpenTickets}/{candidate.MaxOpenTickets}, oldest last assignment).",
                        ticket.ReporterId, null, "System");
                    await _auditService.Log(null, "StatusChange", ticket.Id,
                        $"Ticket {ticket.TrackingNumber}: Pending -> Assigned (auto-assignment).",
                        ticket.ReporterId, null, "System");

                    await _notificationService.NotifyAsync(ticket.ReporterId, ticket.Id, ticket.TrackingNumber,
                        $"Ticket {ticket.TrackingNumber} was assigned.", $"/Tickets/Details/{ticket.Id}");
                    await _notificationService.NotifyAsync(candidate.User.Id, ticket.Id, ticket.TrackingNumber,
                        $"Ticket {ticket.TrackingNumber} was assigned to you.", $"/Tickets/Details/{ticket.Id}");

                    if (ownsTransaction) await transaction!.CommitAsync();
                    return true;
                }

                var finallyFlagged = await _dbContext.Tickets
                    .Where(t => t.Id == ticketId && t.AssigneeId == null && t.Status == TicketStatus.Pending)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(t => t.NeedsAssignment, true));
                if (finallyFlagged > 0 && !ticket.NeedsAssignment)
                {
                    await _notificationService.NotifyAdminsAsync(ticket.Id, ticket.TrackingNumber,
                        $"Ticket {ticket.TrackingNumber} needs assignment.", "/Admin/Tickets?needsAssignment=true");
                }

                if (ownsTransaction) await transaction!.CommitAsync();
                return false;
            }
            catch
            {
                if (ownsTransaction)
                {
                    await transaction!.RollbackAsync();
                }
                throw;
            }
        }
        finally
        {
            AssignmentLock.Release();
        }
    }

    public async Task SweepAsync(TicketCategory? category = null)
    {
        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.NeedsAssignment
                && t.Status == TicketStatus.Pending
                && t.AssigneeId == null);

        if (category.HasValue)
        {
            query = query.Where(t => t.Category == category.Value);
        }

        var ticketIds = await query
            .OrderByDescending(t => t.Priority)
            .ThenBy(t => t.CreatedAt)
            .Select(t => t.Id)
            .ToListAsync();

        foreach (var ticketId in ticketIds)
        {
            await TryAutoAssignTicketAsync(ticketId);
        }
    }

    public async Task<(bool Success, string? Error)> ChangeStatusAsync(int ticketId, TicketStatus newStatus, string userId, string? note)
    {
        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId);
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
        var now = DateTime.UtcNow;
        var verificationStartedAt = newStatus switch
        {
            TicketStatus.PendingVerification => now,
            TicketStatus.InProgress => (DateTime?)null,
            _ => ticket.VerificationStartedAt
        };

        // Only one request can apply a transition from the same observed status.
        var affected = await _dbContext.Tickets
            .Where(t => t.Id == ticketId && t.Status == oldStatus)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Status, newStatus)
                .SetProperty(t => t.VerificationStartedAt, verificationStartedAt));

        if (affected == 0)
        {
            var currentStatus = await _dbContext.Tickets
                .AsNoTracking()
                .Where(t => t.Id == ticketId)
                .Select(t => (TicketStatus?)t.Status)
                .FirstOrDefaultAsync();

            var error = currentStatus is null
                ? "Ticket not found."
                : currentStatus == newStatus
                    ? $"Ticket status is already {currentStatus}."
                    : $"Ticket status changed concurrently to {currentStatus}; refresh and try again.";
            return await DenyStatusChangeAsync(ticket, userId, newStatus, error);
        }

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = newStatus,
            ChangedByUserId = userId,
            ChangedAt = now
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

        await _dbContext.SaveChangesAsync();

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

        await SweepAsync(ticket.Category);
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

        var ticket = await _dbContext.Tickets
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == ticketId);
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
        var now = DateTime.UtcNow;

        // Only one request can apply this transition from the same observed status.
        var affected = await _dbContext.Tickets
            .Where(t => t.Id == ticketId && t.Status == oldStatus)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Status, TicketStatus.InvalidSpam)
                .SetProperty(t => t.NeedsAssignment, false));

        if (affected == 0)
        {
            var currentStatus = await _dbContext.Tickets
                .AsNoTracking()
                .Where(t => t.Id == ticketId)
                .Select(t => (TicketStatus?)t.Status)
                .FirstOrDefaultAsync();

            var error = currentStatus is null
                ? "Ticket not found."
                : currentStatus == TicketStatus.InvalidSpam
                    ? "This ticket is already invalid/spam."
                    : $"Ticket status changed concurrently to {currentStatus}; refresh and try again.";
            return await DenyMarkInvalidAsync(ticket, ticketId, userId, error, reason, actorName);
        }

        _dbContext.TicketStatusHistories.Add(new TicketStatusHistory
        {
            TicketId = ticket.Id,
            Status = TicketStatus.InvalidSpam,
            ChangedByUserId = userId,
            ChangedAt = now
        });

        // Store the reason on the ticket as a note for visibility.
        _dbContext.TicketNotes.Add(new TicketNote
        {
            TicketId = ticket.Id,
            AuthorId = userId,
            Note = $"Marked invalid/spam: {reason!.Trim()}"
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

        await SweepAsync(ticket.Category);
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

        await SweepAsync(ticket.Category);
    }
}