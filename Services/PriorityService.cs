using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace appdevPUPSCOUT.Services;

public class PriorityService(ApplicationDbContext dbContext, IConfiguration configuration, AuditService auditService)
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly IConfiguration _configuration = configuration;
    private readonly AuditService _auditService = auditService;

    // Manual priority is limited to these values; Critical cannot be chosen.
    public static bool IsManualPriorityAllowed(TicketPriority priority)
        => priority is TicketPriority.Low or TicketPriority.Medium or TicketPriority.High;

    public static bool TryParseUrgency(string? value, out TicketPriority urgency)
    {
        var text = value?.Trim();
        if (string.Equals(text, nameof(TicketPriority.Low), StringComparison.OrdinalIgnoreCase))
        {
            urgency = TicketPriority.Low;
            return true;
        }

        if (string.Equals(text, nameof(TicketPriority.Medium), StringComparison.OrdinalIgnoreCase))
        {
            urgency = TicketPriority.Medium;
            return true;
        }

        if (string.Equals(text, nameof(TicketPriority.High), StringComparison.OrdinalIgnoreCase))
        {
            urgency = TicketPriority.High;
            return true;
        }

        urgency = TicketPriority.Medium;
        return false;
    }

    public static string CleanUrgencyReason(string? value)
        => value?.Trim() ?? string.Empty;

    public static bool IsValidUrgencyReason(string? value)
    {
        var cleaned = CleanUrgencyReason(value);
        if (cleaned.Length is < 10 or > 200) return false;

        foreach (var character in cleaned)
        {
            if (char.IsControl(character) || character is '<' or '>') return false;
        }

        return true;
    }

    // Starting priority from the reporter's urgency and the equipment safety flag.
    // The category is intentionally not a floor anymore.
    public Task<TicketPriority> CalculatePriorityAsync(Ticket ticket) => CalculateAsync(ticket);

    public async Task<TicketPriority> CalculateAsync(Ticket ticket)
    {
        var equipment = ticket.Equipment
            ?? (ticket.EquipmentId is int equipmentId ? await _dbContext.Equipment.FindAsync(equipmentId) : null);

        return CalculateBase(ticket, equipment);
    }

    // Re-check the rule for all open tickets of the same room/equipment key.
    public Task RecheckPriorityAsync(int roomId, EquipmentKey equipmentKey) => RecheckAsync(roomId, equipmentKey);
    public Task ApplyRuleAsync(int roomId, EquipmentKey equipmentKey) => RecheckAsync(roomId, equipmentKey);

    public async Task RecheckAsync(int roomId, EquipmentKey equipmentKey)
    {
        var threshold = _configuration.GetValue<int>("Priority:OpenReportThreshold", 3);

        var query = _dbContext.Tickets
            .Include(t => t.Equipment)
            .Where(t => t.RoomId == roomId &&
                        t.Status != TicketStatus.Closed && t.Status != TicketStatus.InvalidSpam);

        query = equipmentKey.EquipmentId is int equipmentId
            ? query.Where(t => t.EquipmentId == equipmentId && t.OtherEquipmentNameNormalized == null)
            : query.Where(t => t.EquipmentId == null && t.OtherEquipmentNameNormalized == equipmentKey.OtherNameNormalized);

        var openTickets = await query.ToListAsync();

        var thresholdMet = openTickets.Count >= threshold;

        foreach (var ticket in openTickets)
        {
            // Manual priorities are never overwritten by the rule.
            if (ticket.PriorityIsManual)
            {
                continue;
            }

            var equipment = ticket.Equipment
                ?? (ticket.EquipmentId is int fetchedEquipmentId ? await _dbContext.Equipment.FindAsync(fetchedEquipmentId) : null);
            var basePriority = CalculateBase(ticket, equipment);

            var desired = basePriority;
            if (thresholdMet)
            {
                desired = RaiseOne(desired);
            }

            // Never go past High.
            if (desired > TicketPriority.High)
            {
                desired = TicketPriority.High;
            }

            // Never lower an existing priority.
            if (desired < ticket.Priority)
            {
                desired = ticket.Priority;
            }

            if (desired != ticket.Priority)
            {
                var oldPriority = ticket.Priority;
                ticket.Priority = desired;

                await _auditService.Log(null, "ChangePriority", ticket.Id,
                    $"Ticket {ticket.TrackingNumber} priority changed: {oldPriority} -> {desired} (rule).",
                    ticket.ReporterId, null, "Rule");
            }
        }

        await _dbContext.SaveChangesAsync();
    }

    public async Task<bool> ChangeManualAsync(Ticket ticket, TicketPriority newPriority, string adminId, string? adminName)
    {
        // Reject anything outside Low/Medium/High (e.g. Critical).
        if (!IsManualPriorityAllowed(newPriority))
        {
            return false;
        }

        var oldPriority = ticket.Priority;
        var wasNeedsReview = ticket.NeedsReview;

        ticket.Priority = newPriority;
        ticket.PriorityIsManual = true;
        ticket.NeedsReview = false;

        await _dbContext.SaveChangesAsync();

        var action = wasNeedsReview ? "ReviewPriority" : "ChangePriority";
        var details = wasNeedsReview
            ? $"Ticket {ticket.TrackingNumber} priority reviewed: {oldPriority} -> {newPriority} (review by {adminName ?? adminId}). Needs review cleared."
            : $"Ticket {ticket.TrackingNumber} priority changed: {oldPriority} -> {newPriority} (manual by {adminName ?? adminId}).";

        await _auditService.Log(adminId, action, ticket.Id, details,
            ticket.ReporterId, null, adminName);

        return true;
    }

    private static TicketPriority CalculateBase(Ticket ticket, Equipment? equipment)
    {
        if (equipment is not null && equipment.IsSafetyHazard)
        {
            return TicketPriority.High;
        }

        return ticket.SuggestedPriority > TicketPriority.High
            ? TicketPriority.High
            : ticket.SuggestedPriority;
    }

    private static TicketPriority RaiseOne(TicketPriority priority)
    {
        return priority switch
        {
            TicketPriority.Low => TicketPriority.Medium,
            TicketPriority.Medium => TicketPriority.High,
            _ => TicketPriority.High
        };
    }
}
