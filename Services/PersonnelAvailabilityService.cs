using Microsoft.AspNetCore.Identity;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public class PersonnelAvailabilityService(
    ApplicationDbContext dbContext,
    UserManager<ApplicationUser> userManager,
    AuditService auditService,
    NotificationService notificationService,
    TicketWorkflowService ticketWorkflowService)
{
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly AuditService _auditService = auditService;
    private readonly NotificationService _notificationService = notificationService;
    private readonly TicketWorkflowService _ticketWorkflowService = ticketWorkflowService;

    public static bool IsPersonnelRole(string role)
        => string.Equals(role, "ITPersonnel", StringComparison.Ordinal)
            || string.Equals(role, "MaintenancePersonnel", StringComparison.Ordinal);

    public async Task<(bool Success, string? Error)> ChangeAsync(
        string targetUserId,
        PersonnelAvailability availability,
        int? maxOpenTickets,
        bool updateMaxOpenTickets,
        string actorId,
        string? actorName,
        bool isAdmin)
    {
        if (!isAdmin && !string.Equals(actorId, targetUserId, StringComparison.Ordinal))
        {
            return (false, "You can only change your own availability.");
        }

        if (updateMaxOpenTickets && !isAdmin)
        {
            return (false, "Only admins can change MaxOpenTickets.");
        }

        if (!Enum.IsDefined(availability))
        {
            return (false, "Availability must be Available, Busy, or Off duty.");
        }

        if (maxOpenTickets.HasValue && maxOpenTickets.Value <= 0)
        {
            return (false, "MaxOpenTickets must be a positive number or empty.");
        }

        var target = await _userManager.FindByIdAsync(targetUserId);
        if (target is null) return (false, "User not found.");

        var roles = await _userManager.GetRolesAsync(target);
        var personnelRoles = roles.Where(IsPersonnelRole).ToList();
        if (personnelRoles.Count == 0)
        {
            return (false, "Availability only applies to IT and maintenance personnel.");
        }

        var oldAvailability = target.Availability;
        var oldMax = target.MaxOpenTickets;
        var availabilityChanged = oldAvailability != availability;
        var maxChanged = updateMaxOpenTickets && oldMax != maxOpenTickets;

        if (!availabilityChanged && !maxChanged)
        {
            return (true, null);
        }

        if (availabilityChanged)
        {
            target.Availability = availability;
        }

        if (maxChanged)
        {
            target.MaxOpenTickets = maxOpenTickets;
        }

        await _dbContext.SaveChangesAsync();

        if (availabilityChanged)
        {
            await _auditService.Log(actorId, "AvailabilityChange", null,
                $"Availability changed from {oldAvailability} to {availability}.",
                target.Id, target.Email, actorName);
        }

        if (maxChanged)
        {
            var oldMaxText = oldMax?.ToString() ?? "unset";
            var newMaxText = maxOpenTickets?.ToString() ?? "unset";
            await _auditService.Log(actorId, "MaxOpenTicketsChange", null,
                $"MaxOpenTickets changed from {oldMaxText} to {newMaxText}.",
                target.Id, target.Email, actorName);
        }

        if (availabilityChanged && availability != PersonnelAvailability.Available)
        {
            await _notificationService.NotifyAdminsAsync(null, "Personnel",
                $"{target.Email} is now {availability}. Their current tickets stay assigned.",
                "/Admin/Tickets");
        }

        var shouldSweep = (availabilityChanged && availability == PersonnelAvailability.Available)
            || maxChanged;
        if (shouldSweep)
        {
            foreach (var category in personnelRoles.SelectMany(RoutingService.GetCategoriesForRole).Distinct())
            {
                await _ticketWorkflowService.SweepAsync(category);
            }
        }

        return (true, null);
    }
}
