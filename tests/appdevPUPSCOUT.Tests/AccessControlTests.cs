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
    public async Task Details_ReporterAssigneeStaffAndAdminCanView()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var allowed = new[]
        {
            (User: data.Reporter, Roles: new[] { "Student" }),
            (User: data.Assignee, Roles: new[] { "ITPersonnel" }),
            (User: data.Staff, Roles: new[] { "ITPersonnel" }),
            (User: data.Admin, Roles: new[] { "Admin" })
        };

        foreach (var (user, roles) in allowed)
        {
            var controller = db.CreateTicketsController(user, roles);
            Assert.IsType<ViewResult>(await controller.Details(data.Ticket.Id));
        }
    }

    [Fact]
    public async Task AddComment_UnrelatedUserIsBlocked()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);

        var unrelatedController = db.CreateTicketsController(data.Unrelated, "Student");
        var forbidden = await unrelatedController.AddComment(data.Ticket.Id, "unauthorized");
        Assert.IsType<ForbidResult>(forbidden);

        db.Db.ChangeTracker.Clear();
        Assert.Equal(0, await db.Db.TicketComments.CountAsync(c => c.TicketId == data.Ticket.Id));

        var reporterController = db.CreateTicketsController(data.Reporter, "Student");
        var allowed = await reporterController.AddComment(data.Ticket.Id, "authorized");
        Assert.IsType<RedirectToActionResult>(allowed);

        db.Db.ChangeTracker.Clear();
        var comment = await db.Db.TicketComments.AsNoTracking()
            .SingleAsync(c => c.TicketId == data.Ticket.Id);
        Assert.Equal("authorized", comment.Content);
        Assert.Equal(data.Reporter.Id, comment.AuthorId);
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
    public async Task Photo_UnrelatedUserGetsNotFoundEvenWithAnotherPhotoId()
    {
        await using var db = new TestDb();
        var data = await SeedAsync(db);
        var root = Path.Combine(Path.GetTempPath(), "pupscout-tests", Guid.NewGuid().ToString("N"));
        var uploadDir = Path.Combine(root, "uploads", "tickets", "1");
        Directory.CreateDirectory(uploadDir);
        var filePath = Path.Combine(uploadDir, "test.jpg");
        await File.WriteAllBytesAsync(filePath, new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46 });

        try
        {
            db.Environment.ContentRootPath = root;
            var photo = new TicketPhoto
            {
                TicketId = data.Ticket.Id,
                FilePath = "uploads/tickets/1/test.jpg",
                CreatedAt = DateTime.UtcNow
            };
            var otherPhoto = new TicketPhoto
            {
                TicketId = data.OtherTicket.Id,
                FilePath = "uploads/tickets/1/test.jpg",
                CreatedAt = DateTime.UtcNow
            };
            db.Db.TicketPhotos.AddRange(photo, otherPhoto);
            await db.Db.SaveChangesAsync();

            var unrelatedController = db.CreateTicketsController(data.Unrelated, "Student");
            Assert.IsType<NotFoundResult>(await unrelatedController.Photo(photo.Id));
            Assert.IsType<NotFoundResult>(await unrelatedController.Photo(otherPhoto.Id));

            var reporterController = db.CreateTicketsController(data.Reporter, "Student");
            var fileResult = Assert.IsType<PhysicalFileResult>(await reporterController.Photo(photo.Id));
            Assert.Equal(filePath, fileResult.FileName);
            Assert.Equal("image/jpeg", fileResult.ContentType);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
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
        var assignee = await db.CreateUserAsync("assignee@example.com", "ITPersonnel");
        var unrelated = await db.CreateUserAsync("unrelated@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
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

        return new AccessData(reporter, assignee, unrelated, staff, admin, ticket, otherTicket);
    }

    private sealed record AccessData(
        ApplicationUser Reporter,
        ApplicationUser Assignee,
        ApplicationUser Unrelated,
        ApplicationUser Staff,
        ApplicationUser Admin,
        Ticket Ticket,
        Ticket OtherTicket);
}
