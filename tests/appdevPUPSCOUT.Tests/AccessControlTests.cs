using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class AccessControlTests
{
    [Fact]
    public async Task Details_UnrelatedUserCannotViewByChangingTicketId()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var controller = db.CreateTicketsController(data.Unrelated, "Student");

        Assert.IsType<ForbidResult>(await controller.Details(data.Ticket.Id));
        Assert.IsType<ForbidResult>(await controller.Details(data.OtherTicket.Id));
    }

    [Fact]
    public async Task Details_ReporterCurrentAssigneeAndAdminCanView()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var allowed = new[]
        {
            (User: data.Reporter, Roles: new[] { "Student" }),
            (User: data.Assignee, Roles: new[] { "ITPersonnel" }),
            (User: data.Admin, Roles: new[] { "Admin" })
        };

        foreach (var (user, roles) in allowed)
        {
            var controller = db.CreateTicketsController(user, roles);
            Assert.IsType<ViewResult>(await controller.Details(data.Ticket.Id));
        }

        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.Staff, "ITPersonnel").Details(data.Ticket.Id));
        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.MaintenanceStaff, "MaintenancePersonnel").Details(data.Ticket.Id));
    }

    [Fact]
    public async Task DetailsLoadsReporterAndAssigneeForAdmin()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);
        db.Db.ChangeTracker.Clear();

        var result = Assert.IsType<ViewResult>(
            await db.CreateTicketsController(data.Admin, "Admin").Details(data.Ticket.Id));
        var ticket = Assert.IsType<Ticket>(result.Model);

        Assert.Equal(data.Reporter.Email, ticket.Reporter?.Email);
        Assert.Equal(data.Assignee.Email, ticket.Assignee?.Email);
    }

    [Fact]
    public async Task AddComment_UnrelatedAndUnassignedStaffAreBlocked()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.Unrelated, "Student")
            .AddComment(data.Ticket.Id, "unauthorized"));
        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.Staff, "ITPersonnel")
            .AddComment(data.Ticket.Id, "unauthorized"));
        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.MaintenanceStaff, "MaintenancePersonnel")
            .AddComment(data.Ticket.Id, "unauthorized"));

        db.Db.ChangeTracker.Clear();
        Assert.Equal(0, await db.Db.TicketComments.CountAsync(c => c.TicketId == data.Ticket.Id));

        var reporterController = db.CreateTicketsController(data.Reporter, "Student");
        Assert.IsType<RedirectToActionResult>(await reporterController.AddComment(data.Ticket.Id, "reporter comment"));

        var assigneeController = db.CreateTicketsController(data.Assignee, "ITPersonnel");
        Assert.IsType<RedirectToActionResult>(await assigneeController.AddComment(data.Ticket.Id, "assignee comment"));

        db.Db.ChangeTracker.Clear();
        var comments = await db.Db.TicketComments.AsNoTracking()
            .Where(c => c.TicketId == data.Ticket.Id)
            .OrderBy(c => c.Id)
            .ToListAsync();
        Assert.Equal(2, comments.Count);
        Assert.Equal(data.Reporter.Id, comments[0].AuthorId);
        Assert.Equal(data.Assignee.Id, comments[1].AuthorId);
    }

    [Fact]
    public async Task PreviousAssigneeLosesAccessAfterReassignment()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var previous = await db.CreatePersonnelAsync("previous@example.com", "MaintenancePersonnel");
        var current = await db.CreatePersonnelAsync("current@example.com", "MaintenancePersonnel");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Assigned,
            assignee: previous);

        var reassigned = await db.Workflow.AssignTicketAsync(ticket.Id, current.Id, admin.Id, admin.Email);
        Assert.True(reassigned.Success, reassigned.Error);

        Assert.IsType<ForbidResult>(await db.CreateTicketsController(previous, "MaintenancePersonnel")
            .Details(ticket.Id));
        Assert.IsType<ForbidResult>(await db.CreateTicketsController(previous, "MaintenancePersonnel")
            .AddComment(ticket.Id, "old assignee"));

        Assert.IsType<ViewResult>(await db.CreateTicketsController(current, "MaintenancePersonnel")
            .Details(ticket.Id));
        Assert.IsType<RedirectToActionResult>(await db.CreateTicketsController(current, "MaintenancePersonnel")
            .AddComment(ticket.Id, "current assignee"));

        Assert.IsType<ViewResult>(await db.CreateTicketsController(reporter, "Student").Details(ticket.Id));
        Assert.IsType<ViewResult>(await db.CreateTicketsController(admin, "Admin").Details(ticket.Id));
    }

    [Fact]
    public async Task UpdateStatus_UsesSameTicketAccessRule()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.Staff, "ITPersonnel")
            .UpdateStatus(data.Ticket.Id, TicketStatus.PendingVerification, "staff update"));
        Assert.IsType<ForbidResult>(await db.CreateTicketsController(data.OtherAssignee, "ITPersonnel")
            .UpdateStatus(data.Ticket.Id, TicketStatus.PendingVerification, "other update"));

        var reporterResult = await db.CreateTicketsController(data.Reporter, "Student")
            .UpdateStatus(data.Ticket.Id, TicketStatus.PendingVerification, "reporter update");
        Assert.IsType<RedirectToActionResult>(reporterResult);

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == data.Ticket.Id);
        Assert.Equal(TicketStatus.PendingVerification, stored.Status);

        var room = await db.Db.Rooms.FindAsync(data.Ticket.RoomId);
        var equipment = await db.Db.Equipment.FindAsync(data.Ticket.EquipmentId!.Value);
        var nextTicket = await db.CreateTicketAsync(
            data.Reporter,
            room!,
            equipment!,
            TicketStatus.Assigned,
            assignee: data.Assignee);
        var assigneeResult = await db.CreateTicketsController(data.Assignee, "ITPersonnel")
            .UpdateStatus(nextTicket.Id, TicketStatus.InProgress, "assignee update");
        Assert.IsType<RedirectToActionResult>(assigneeResult);

        db.Db.ChangeTracker.Clear();
        var updatedByAssignee = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == nextTicket.Id);
        Assert.Equal(TicketStatus.InProgress, updatedByAssignee.Status);
    }

    [Fact]
    public async Task RemoveComment_OnlyAdminIsAllowed()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);
        var comment = new TicketComment
        {
            TicketId = data.Ticket.Id,
            AuthorId = data.Reporter.Id,
            AuthorRole = "Reporter",
            Content = "hello",
            CreatedAt = DateTime.UtcNow
        };
        db.Db.TicketComments.Add(comment);
        await db.Db.SaveChangesAsync();

        var reporterController = db.CreateTicketsController(data.Reporter, "Student");
        Assert.IsType<ForbidResult>(await reporterController.RemoveComment(data.Ticket.Id, comment.Id));

        var adminController = db.CreateTicketsController(data.Admin, "Admin");
        Assert.IsType<RedirectToActionResult>(await adminController.RemoveComment(data.Ticket.Id, comment.Id));

        db.Db.ChangeTracker.Clear();
        Assert.False(await db.Db.TicketComments.AnyAsync(c => c.Id == comment.Id));
    }

    [Fact]
    public async Task Track_UnrelatedUserCannotOpenByTrackingNumber()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var unrelatedController = db.CreateTicketsController(data.Unrelated, "Student");
        Assert.IsType<ForbidResult>(await unrelatedController.Track(data.Ticket.TrackingNumber));

        var reporterController = db.CreateTicketsController(data.Reporter, "Student");
        var result = Assert.IsType<RedirectToActionResult>(await reporterController.Track(data.Ticket.TrackingNumber));
        Assert.Equal("Details", result.ActionName);
    }

    [Fact]
    public async Task AssignedAndMyReportsLists_OnlyShowCurrentUsersTickets()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);
        var otherTicket = await db.CreateTicketAsync(
            data.Unrelated,
            await db.Db.Rooms.FindAsync(data.Ticket.RoomId) ?? throw new InvalidOperationException(),
            await db.Db.Equipment.FindAsync(data.Ticket.EquipmentId!.Value) ?? throw new InvalidOperationException(),
            TicketStatus.InProgress,
            assignee: data.OtherAssignee);

        var assigned = Assert.IsType<ViewResult>(
            await db.CreateTicketsController(data.Assignee, "ITPersonnel").Assigned(null, null));
        var assignedTickets = Assert.IsAssignableFrom<IEnumerable<Ticket>>(assigned.Model).ToList();
        Assert.Single(assignedTickets);
        Assert.Equal(data.Ticket.Id, assignedTickets[0].Id);

        var staffAssigned = Assert.IsType<ViewResult>(
            await db.CreateTicketsController(data.Staff, "ITPersonnel").Assigned(null, null));
        Assert.Empty(Assert.IsAssignableFrom<IEnumerable<Ticket>>(staffAssigned.Model));

        var myReports = Assert.IsType<ViewResult>(
            await db.CreateTicketsController(data.Reporter, "Student").MyReports(null));
        var reportedTickets = Assert.IsAssignableFrom<IEnumerable<Ticket>>(myReports.Model).ToList();
        Assert.DoesNotContain(reportedTickets, t => t.Id == otherTicket.Id);
        Assert.All(reportedTickets, t => Assert.Equal(data.Reporter.Id, t.ReporterId));
    }

    [Fact]
    public async Task OpenTicketsJson_OnlyReturnsTicketsTheUserMayAccess()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);
        var room = await db.Db.Rooms.FindAsync(data.Ticket.RoomId) ?? throw new InvalidOperationException();
        var equipment = await db.Db.Equipment.FindAsync(data.Ticket.EquipmentId!.Value)
            ?? throw new InvalidOperationException();
        var otherTicket = await db.CreateTicketAsync(
            data.Unrelated,
            room,
            equipment,
            TicketStatus.InProgress,
            assignee: data.OtherAssignee);

        var assigneeJson = System.Text.Json.JsonSerializer.Serialize(
            Assert.IsType<JsonResult>(
                await db.CreateTicketsController(data.Assignee, "ITPersonnel")
                    .GetOpenTickets(room.Id, equipment.Id, null)).Value);
        Assert.Contains(data.Ticket.TrackingNumber, assigneeJson, StringComparison.Ordinal);
        Assert.DoesNotContain(otherTicket.TrackingNumber, assigneeJson, StringComparison.Ordinal);

        var staffJson = System.Text.Json.JsonSerializer.Serialize(
            Assert.IsType<JsonResult>(
                await db.CreateTicketsController(data.Staff, "ITPersonnel")
                    .GetOpenTickets(room.Id, equipment.Id, null)).Value);
        Assert.DoesNotContain(data.Ticket.TrackingNumber, staffJson, StringComparison.Ordinal);
        Assert.DoesNotContain(otherTicket.TrackingNumber, staffJson, StringComparison.Ordinal);

        var adminJson = System.Text.Json.JsonSerializer.Serialize(
            Assert.IsType<JsonResult>(
                await db.CreateTicketsController(data.Admin, "Admin")
                    .GetOpenTickets(room.Id, equipment.Id, null)).Value);
        Assert.Contains(data.Ticket.TrackingNumber, adminJson, StringComparison.Ordinal);
        Assert.Contains(otherTicket.TrackingNumber, adminJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Notifications_OnlyOwnerSeesAndMarksOwnNotifications()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var reporterNotification = new Notification
        {
            UserId = data.Reporter.Id,
            Message = "reporter message",
            CreatedAt = DateTime.UtcNow
        };
        var unrelatedNotification = new Notification
        {
            UserId = data.Unrelated.Id,
            Message = "unrelated message",
            CreatedAt = DateTime.UtcNow
        };
        db.Db.Notifications.AddRange(reporterNotification, unrelatedNotification);
        await db.Db.SaveChangesAsync();

        var controller = db.CreateNotificationsController(data.Unrelated, "Student");

        var index = Assert.IsType<ViewResult>(await controller.Index());
        var notifications = Assert.IsAssignableFrom<IEnumerable<Notification>>(index.Model).ToList();
        Assert.Single(notifications);
        Assert.Equal(unrelatedNotification.Id, notifications[0].Id);

        Assert.IsType<RedirectToActionResult>(await controller.MarkRead(reporterNotification.Id));

        db.Db.ChangeTracker.Clear();
        var stillUnread = await db.Db.Notifications.AsNoTracking()
            .SingleAsync(n => n.Id == reporterNotification.Id);
        Assert.False(stillUnread.IsRead);

        Assert.IsType<RedirectToActionResult>(await controller.MarkRead(unrelatedNotification.Id));

        db.Db.ChangeTracker.Clear();
        var read = await db.Db.Notifications.AsNoTracking()
            .SingleAsync(n => n.Id == unrelatedNotification.Id);
        Assert.True(read.IsRead);
    }

    private static async Task<AccessData> SeedAsync(TestDb db)
    {
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var assignee = await db.CreatePersonnelAsync("assignee@example.com", "ITPersonnel");
        var otherAssignee = await db.CreatePersonnelAsync("other-assignee@example.com", "ITPersonnel");
        var unrelated = await db.CreateUserAsync("unrelated@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var maintenanceStaff = await db.CreateUserAsync("maintenance@example.com", "MaintenancePersonnel");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();

        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            assignee: assignee);
        var otherTicket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending);

        return new AccessData(
            reporter, assignee, otherAssignee, unrelated, staff, maintenanceStaff, admin, ticket, otherTicket);
    }

    private sealed record AccessData(
        ApplicationUser Reporter,
        ApplicationUser Assignee,
        ApplicationUser OtherAssignee,
        ApplicationUser Unrelated,
        ApplicationUser Staff,
        ApplicationUser MaintenanceStaff,
        ApplicationUser Admin,
        Ticket Ticket,
        Ticket OtherTicket);
}
