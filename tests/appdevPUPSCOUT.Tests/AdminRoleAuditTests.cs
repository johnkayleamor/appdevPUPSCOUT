using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class AdminRoleAuditTests
{
    [Fact]
    public async Task InvalidRoleIsAudited()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        var target = await db.CreateUserAsync("student@pup.edu.ph", "Student");
        var controller = db.CreateAdminController(admin, "Admin");

        var result = await controller.ChangeRole(target.Id, "SuperAdmin");

        Assert.IsType<BadRequestResult>(result);
        var log = await SingleAuditAsync(db);
        Assert.Equal(admin.Id, log.AdminId);
        Assert.Equal(target.Id, log.TargetUserId);
        Assert.Equal("ChangeRoleBlocked", log.Action);
        Assert.Contains("invalid role", log.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingUserIsAuditedAsNotFound()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        var controller = db.CreateAdminController(admin, "Admin");

        var result = await controller.ChangeRole("missing-user-id", "Admin");

        Assert.IsType<NotFoundResult>(result);
        var log = await SingleAuditAsync(db);
        Assert.Equal(admin.Id, log.AdminId);
        Assert.Equal("missing-user-id", log.TargetUserId);
        Assert.Equal("not found", log.TargetUserEmail);
        Assert.Equal("ChangeRoleBlocked", log.Action);
        Assert.Contains("missing user", log.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SelfRoleChangeIsAudited()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        await db.RoleManager.CreateAsync(new IdentityRole("Student"));
        var controller = db.CreateAdminController(admin, "Admin");

        var result = await controller.ChangeRole(admin.Id, "Student");

        Assert.IsType<RedirectToActionResult>(result);
        var log = await SingleAuditAsync(db);
        Assert.Equal(admin.Id, log.AdminId);
        Assert.Equal(admin.Id, log.TargetUserId);
        Assert.Equal("ChangeRoleBlocked", log.Action);
        Assert.Contains("own role", log.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LastAdminRoleChangeIsAudited()
    {
        await using var db = new TestDb();
        var target = await db.CreateUserAsync("lastadmin@pup.edu.ph", "Admin");
        var actor = await db.CreateUserAsync("oldadmin@pup.edu.ph", "Admin");
        actor.IsDeactivated = true;
        await db.UserManager.UpdateAsync(actor);
        await db.RoleManager.CreateAsync(new IdentityRole("Student"));
        var controller = db.CreateAdminController(actor, "Admin");

        var result = await controller.ChangeRole(target.Id, "Student");

        Assert.IsType<RedirectToActionResult>(result);
        var log = await SingleAuditAsync(db);
        Assert.Equal(actor.Id, log.AdminId);
        Assert.Equal(target.Id, log.TargetUserId);
        Assert.Equal("ChangeRoleBlocked", log.Action);
        Assert.Contains("last active admin", log.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChangeRoleReplacesMultipleRolesWithOne()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        var target = await db.CreateUserAsync("multi@pup.edu.ph", "Student", "Teacher");
        var controller = db.CreateAdminController(admin, "Admin");

        var result = await controller.ChangeRole(target.Id, "Teacher");

        Assert.IsType<RedirectToActionResult>(result);
        var roles = await db.UserManager.GetRolesAsync(target);
        Assert.Equal("Teacher", Assert.Single(roles));
        var log = await SingleAuditAsync(db);
        Assert.Contains("Student", log.Details, StringComparison.Ordinal);
        Assert.Contains("Teacher", log.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MultiRoleLastAdminCannotBeDemoted()
    {
        await using var db = new TestDb();
        var target = await db.CreateUserAsync("legacyadmin@pup.edu.ph", "Admin", "Teacher");
        var actor = await db.CreateUserAsync("oldadmin@pup.edu.ph", "Admin");
        actor.IsDeactivated = true;
        await db.UserManager.UpdateAsync(actor);
        await db.RoleManager.CreateAsync(new IdentityRole("Student"));
        var controller = db.CreateAdminController(actor, "Admin");

        var result = await controller.ChangeRole(target.Id, "Student");

        Assert.IsType<RedirectToActionResult>(result);
        var log = await SingleAuditAsync(db);
        Assert.Equal("ChangeRoleBlocked", log.Action);
        Assert.Contains("last active admin", log.Reason, StringComparison.OrdinalIgnoreCase);
        var roles = await db.UserManager.GetRolesAsync(target);
        Assert.Equal(2, roles.Count);
    }

    [Fact]
    public async Task UsersPageShowsSingleRoleForLegacyMultiRoleUser()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        var target = await db.CreateUserAsync("legacy@pup.edu.ph", "Admin", "Teacher");
        var controller = db.CreateAdminController(admin, "Admin");

        var result = await controller.Users();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsAssignableFrom<IEnumerable<appdevPUPSCOUT.Models.UserRoleViewModel>>(view.Model);
        var row = Assert.Single(model, item => item.UserId == target.Id);
        Assert.Equal("Admin", row.SelectedRole);
        Assert.Equal(2, row.Roles.Count);
    }

    private static async Task<appdevPUPSCOUT.Models.AuditLog> SingleAuditAsync(TestDb db)
    {
        db.Db.ChangeTracker.Clear();
        return await db.Db.AuditLogs.AsNoTracking().SingleAsync();
    }
}
