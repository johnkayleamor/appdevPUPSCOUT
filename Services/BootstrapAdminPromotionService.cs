using Microsoft.AspNetCore.Identity;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Services;

public class BootstrapAdminPromotionService(
    UserManager<ApplicationUser> userManager,
    AuditService auditService)
{
    private readonly UserManager<ApplicationUser> _userManager = userManager;
    private readonly AuditService _auditService = auditService;

    public async Task PromoteAsync(ApplicationUser target, string actorName = "Startup")
    {
        // Replace every old role with Admin so the account has one role only.
        var oldRoles = await RoleAssignment.SetSingleRoleAsync(
            _userManager, target, RoleAssignment.AdminRole);

        var oldRoleText = oldRoles.Count == 0 ? "none" : string.Join(", ", oldRoles);
        await _auditService.Log(null, "BootstrapAdmin", null,
            $"Promoted {target.Email} from {oldRoleText} to {RoleAssignment.AdminRole} via Bootstrap:AdminEmail.",
            target.Id, target.Email, actorName);
    }
}
