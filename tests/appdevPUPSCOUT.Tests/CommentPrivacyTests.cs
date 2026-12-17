using appdevPUPSCOUT.Models;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class CommentPrivacyTests
{
    [Fact]
    public void CommentAuthorShowsEmailOnlyToAdmins()
    {
        var comment = new TicketComment
        {
            AuthorId = "author-id",
            AuthorRole = "Reporter",
            Author = new ApplicationUser { Email = "reporter@example.com" }
        };

        Assert.Equal("Reporter", TicketDisplay.CommentAuthor(comment, false));
        Assert.Equal("reporter@example.com", TicketDisplay.CommentAuthor(comment, true));
        Assert.DoesNotContain("@", TicketDisplay.CommentAuthor(comment, false), StringComparison.Ordinal);
    }

    [Fact]
    public void NoteAuthorShowsRoleOnlyToNonAdmins()
    {
        var reporter = new ApplicationUser { Id = "reporter-id", Email = "reporter@example.com" };
        var assignee = new ApplicationUser { Id = "assignee-id", Email = "assignee@example.com" };
        var admin = new ApplicationUser { Id = "admin-id", Email = "admin@example.com" };
        var ticket = new Ticket { ReporterId = reporter.Id, AssigneeId = assignee.Id };

        var reporterNote = new TicketNote { AuthorId = reporter.Id, Author = reporter };
        var assigneeNote = new TicketNote { AuthorId = assignee.Id, Author = assignee };
        var adminNote = new TicketNote { AuthorId = admin.Id, Author = admin };

        Assert.Equal("Reporter", TicketDisplay.NoteAuthor(reporterNote, ticket, false));
        Assert.Equal("Assignee", TicketDisplay.NoteAuthor(assigneeNote, ticket, false));
        Assert.Equal("Staff", TicketDisplay.NoteAuthor(adminNote, ticket, false));
        Assert.Equal("reporter@example.com", TicketDisplay.NoteAuthor(reporterNote, ticket, true));
        Assert.Equal("admin@example.com", TicketDisplay.NoteAuthor(adminNote, ticket, true));
    }

    [Fact]
    public async Task CommentAuditAndNotificationTextDoNotIncludeAuthorEmail()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var assignee = await db.CreatePersonnelAsync("assignee@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            assignee: assignee);

        var result = await db.Workflow.AddCommentAsync(ticket.Id, reporter.Id, "A comment without an address.");
        Assert.True(result.Success, result.Error);

        db.Db.ChangeTracker.Clear();
        var notifications = await db.Db.Notifications.AsNoTracking()
            .Where(n => n.TicketId == ticket.Id)
            .ToListAsync();
        Assert.NotEmpty(notifications);
        Assert.All(notifications, n =>
            Assert.DoesNotContain(reporter.Email!, n.Message, StringComparison.OrdinalIgnoreCase));

        while (db.EmailQueue.Reader.TryRead(out var message))
        {
            Assert.DoesNotContain(reporter.Email!, message.Body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(reporter.Email!, message.Subject, StringComparison.OrdinalIgnoreCase);
        }

        var audits = await db.Db.AuditLogs.AsNoTracking()
            .Where(a => a.TicketId == ticket.Id && a.Details != null)
            .Select(a => a.Details!)
            .ToListAsync();
        Assert.All(audits, details =>
            Assert.DoesNotContain(reporter.Email!, details, StringComparison.OrdinalIgnoreCase));
    }
}
