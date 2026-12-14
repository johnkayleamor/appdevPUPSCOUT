using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using appdevPUPSCOUT.Data;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public class RoutingService(UserManager<ApplicationUser> userManager, ApplicationDbContext dbContext, IConfiguration configuration)
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly ApplicationDbContext _dbContext = dbContext;
    private readonly IConfiguration _configuration = configuration;

    private static readonly TicketStatus[] OpenStatuses =
    {
        TicketStatus.Assigned,
        TicketStatus.InProgress,
        TicketStatus.PendingVerification
    };

    public static string GetRoleForCategory(TicketCategory category)
        => category == TicketCategory.Hardware ? "ITPersonnel" : "MaintenancePersonnel";

    public static IEnumerable<TicketCategory> GetCategoriesForRole(string role)
    {
        if (string.Equals(role, "ITPersonnel", StringComparison.Ordinal))
        {
            yield return TicketCategory.Hardware;
        }
        else if (string.Equals(role, "MaintenancePersonnel", StringComparison.Ordinal))
        {
            yield return TicketCategory.Facility;
        }
    }

    public int GetEffectiveMaxOpenTickets(ApplicationUser user)
    {
        var defaultMax = _configuration.GetValue<int>("Assignment:DefaultMaxOpenTickets", 5);
        if (defaultMax <= 0) defaultMax = 5;
        return user.MaxOpenTickets ?? defaultMax;
    }

    public async Task<StaffAssignmentOption?> SelectCandidateAsync(Ticket ticket)
    {
        var role = GetRoleForCategory(ticket.Category);
        var users = await _userManager.GetUsersInRoleAsync(role);
        var now = DateTimeOffset.UtcNow;

        var candidates = users
            .Where(user => user.Id != ticket.ReporterId)
            .Where(user => user.Availability == PersonnelAvailability.Available)
            .Where(user => !user.IsDeactivated)
            .Where(user => !SuspensionPolicy.IsSuspended(user, now))
            .ToList();

        if (candidates.Count == 0) return null;

        var candidateIds = candidates.Select(user => user.Id).ToList();
        var openCounts = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssigneeId != null && candidateIds.Contains(t.AssigneeId))
            .Where(t => OpenStatuses.Contains(t.Status))
            .GroupBy(t => t.AssigneeId!)
            .Select(group => new { AssigneeId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.AssigneeId, row => row.Count);

        return candidates
            .Select(user => new StaffAssignmentOption
            {
                User = user,
                Availability = user.Availability,
                OpenTickets = openCounts.GetValueOrDefault(user.Id),
                MaxOpenTickets = GetEffectiveMaxOpenTickets(user)
            })
            .Where(option => option.OpenTickets < option.MaxOpenTickets)
            .OrderBy(option => option.OpenTickets)
            .ThenBy(option => option.User.LastAssignedAt ?? DateTime.MinValue)
            .ThenBy(option => option.User.Email, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
    }

    public async Task<int> GetOpenCountAsync(string userId, int? excludeTicketId = null)
    {
        var query = _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssigneeId == userId && OpenStatuses.Contains(t.Status));

        if (excludeTicketId.HasValue)
        {
            query = query.Where(t => t.Id != excludeTicketId.Value);
        }

        return await query.CountAsync();
    }

    public async Task<List<StaffAssignmentOption>> GetStaffOptionsAsync()
    {
        var users = new List<ApplicationUser>();
        foreach (var role in new[] { "ITPersonnel", "MaintenancePersonnel" })
        {
            users.AddRange(await _userManager.GetUsersInRoleAsync(role));
        }

        users = users.DistinctBy(user => user.Id).OrderBy(user => user.Email).ToList();
        if (users.Count == 0) return new List<StaffAssignmentOption>();

        var userIds = users.Select(user => user.Id).ToList();
        var openCounts = await _dbContext.Tickets
            .AsNoTracking()
            .Where(t => t.AssigneeId != null && userIds.Contains(t.AssigneeId))
            .Where(t => OpenStatuses.Contains(t.Status))
            .GroupBy(t => t.AssigneeId!)
            .Select(group => new { AssigneeId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.AssigneeId, row => row.Count);

        return users.Select(user => new StaffAssignmentOption
        {
            User = user,
            Availability = user.Availability,
            OpenTickets = openCounts.GetValueOrDefault(user.Id),
            MaxOpenTickets = GetEffectiveMaxOpenTickets(user)
        }).ToList();
    }
}
