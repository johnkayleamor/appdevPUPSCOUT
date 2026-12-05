using appdevPUPSCOUT.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class BootstrapPromotionTests
{
    [Fact]
    public async Task PromotionReplacesOldRoleWithAdminAndAuditsIt()
    {
        await using var db = new TestDb();
        var user = await db.CreateUserAsync("student@pup.edu.ph", "Student");
        await db.RoleManager.CreateAsync(new IdentityRole("Admin"));
        var service = new BootstrapAdminPromotionService(db.UserManager, db.AuditService);

        await service.PromoteAsync(user);

        var roles = await db.UserManager.GetRolesAsync(user);
        var role = Assert.Single(roles);
        Assert.Equal("Admin", role);

        db.Db.ChangeTracker.Clear();
        var log = await db.Db.AuditLogs.AsNoTracking().SingleAsync();
        Assert.Equal("BootstrapAdmin", log.Action);
        Assert.Equal(user.Id, log.TargetUserId);
        Assert.Contains("Student", log.Details, StringComparison.Ordinal);
        Assert.Contains("Admin", log.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PromotionOfMultiRoleUserLeavesExactlyAdmin()
    {
        await using var db = new TestDb();
        var user = await db.CreateUserAsync("multi@pup.edu.ph", "Student", "Teacher");
        await db.RoleManager.CreateAsync(new IdentityRole("Admin"));
        var service = new BootstrapAdminPromotionService(db.UserManager, db.AuditService);

        await service.PromoteAsync(user);

        var roles = await db.UserManager.GetRolesAsync(user);
        Assert.Equal("Admin", Assert.Single(roles));

        db.Db.ChangeTracker.Clear();
        var log = await db.Db.AuditLogs.AsNoTracking().SingleAsync();
        Assert.Contains("Student", log.Details, StringComparison.Ordinal);
        Assert.Contains("Teacher", log.Details, StringComparison.Ordinal);
        Assert.Contains("Admin", log.Details, StringComparison.Ordinal);
    }
}
