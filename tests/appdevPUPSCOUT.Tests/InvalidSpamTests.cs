using appdevPUPSCOUT.Models;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class InvalidSpamTests
{
    [Fact]
    public async Task NonAdminCannotMarkInvalid()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(reporter, location.Room, location.Equipment);

        var result = await db.Workflow.MarkInvalidAsync(ticket.Id, staff.Id, false, "spam", "Staff");

        Assert.False(result.Success);
        db.Db.ChangeTracker.Clear();
        var unchanged = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.Pending, unchanged.Status);
    }

    [Fact]
    public async Task AdminCannotMarkOwnReportInvalid()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(admin, location.Room, location.Equipment);

        var result = await db.Workflow.MarkInvalidAsync(ticket.Id, admin.Id, true, "spam", "Admin");

        Assert.False(result.Success);
        Assert.Contains("own report", result.Error, StringComparison.OrdinalIgnoreCase);
        db.Db.ChangeTracker.Clear();
        var unchanged = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.Pending, unchanged.Status);
    }

    [Fact]
    public async Task ReasonIsRequired()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(reporter, location.Room, location.Equipment);

        var result = await db.Workflow.MarkInvalidAsync(ticket.Id, admin.Id, true, "   ", "Admin");

        Assert.False(result.Success);
        Assert.Contains("reason is required", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AdminCanMarkAnotherUsersTicketInvalidWithReason()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(reporter, location.Room, location.Equipment);

        var result = await db.Workflow.MarkInvalidAsync(ticket.Id, admin.Id, true, "Duplicate spam report", "Admin");

        Assert.True(result.Success);
        db.Db.ChangeTracker.Clear();
        var updated = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.InvalidSpam, updated.Status);

        var note = await db.Db.TicketNotes.AsNoTracking().SingleAsync(n => n.TicketId == ticket.Id);
        Assert.Contains("Duplicate spam report", note.Note);

        var audit = await db.Db.AuditLogs.AsNoTracking()
            .Where(log => log.TicketId == ticket.Id && log.Action == "MarkInvalid")
            .SingleAsync();
        Assert.Contains("Duplicate spam report", audit.Details);
    }
}
