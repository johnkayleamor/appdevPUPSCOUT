using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;

namespace appdevPUPSCOUT.Tests;

public class ConfirmRejectTests
{
    [Fact]
    public async Task OnlyReporterOrAdminCanConfirmFix()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var unrelated = await db.CreateUserAsync("unrelated@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.PendingVerification);

        var unrelatedController = db.CreateTicketsController(unrelated, "Student");
        var unrelatedResult = await unrelatedController.ConfirmFix(ticket.Id);
        Assert.IsType<ForbidResult>(unrelatedResult);

        var reporterController = db.CreateTicketsController(reporter, "Student");
        var reporterResult = await reporterController.ConfirmFix(ticket.Id);
        Assert.IsType<RedirectToActionResult>(reporterResult);

        db.Db.ChangeTracker.Clear();
        var updated = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.Closed, updated.Status);
        Assert.Equal(TicketClosureType.Confirmed, updated.ClosureType);
    }

    [Fact]
    public async Task AdminConfirmRequiresReasonThenCloses()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.PendingVerification);

        var controller = db.CreateTicketsController(admin, "Admin");
        SetForm(controller, string.Empty);

        var missingReasonResult = await controller.ConfirmFix(ticket.Id);
        Assert.IsType<RedirectToActionResult>(missingReasonResult);

        db.Db.ChangeTracker.Clear();
        var stillPending = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.PendingVerification, stillPending.Status);

        SetForm(controller, "Verified and closed by admin.");
        var successResult = await controller.ConfirmFix(ticket.Id);
        Assert.IsType<RedirectToActionResult>(successResult);

        db.Db.ChangeTracker.Clear();
        var closed = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.Closed, closed.Status);
        Assert.Equal(TicketClosureType.ClosedByAdmin, closed.ClosureType);
    }

    [Fact]
    public async Task ReporterWhoIsAlsoAssigneeCannotConfirmWithoutAdmin()
    {
        await using var db = new TestDb();
        var user = await db.CreateUserAsync("dual@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            user,
            location.Room,
            location.Equipment,
            TicketStatus.PendingVerification,
            assignee: user);

        var userController = db.CreateTicketsController(user, "Student");
        var forbidden = await userController.ConfirmFix(ticket.Id);
        Assert.IsType<ForbidResult>(forbidden);

        var adminController = db.CreateTicketsController(admin, "Admin");
        SetForm(adminController, "Admin confirmed.");
        var allowed = await adminController.ConfirmFix(ticket.Id);
        Assert.IsType<RedirectToActionResult>(allowed);

        db.Db.ChangeTracker.Clear();
        var closed = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.Closed, closed.Status);
    }

    [Fact]
    public async Task OnlyReporterOrAdminCanRejectFix()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var unrelated = await db.CreateUserAsync("unrelated@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.PendingVerification);

        var unrelatedController = db.CreateTicketsController(unrelated, "Student");
        var forbidden = await unrelatedController.RejectFix(ticket.Id, "not fixed");
        Assert.IsType<ForbidResult>(forbidden);

        var reporterController = db.CreateTicketsController(reporter, "Student");
        var allowed = await reporterController.RejectFix(ticket.Id, "not fixed");
        Assert.IsType<RedirectToActionResult>(allowed);

        db.Db.ChangeTracker.Clear();
        var updated = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.InProgress, updated.Status);
        Assert.Equal("not fixed", updated.RejectReason);
    }

    private static void SetForm(Controller controller, string reason)
    {
        controller.ControllerContext.HttpContext.Request.Form =
            new FormCollection(new Dictionary<string, StringValues> { ["reason"] = reason });
    }
}
