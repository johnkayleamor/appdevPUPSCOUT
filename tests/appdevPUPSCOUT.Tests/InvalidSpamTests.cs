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
    public async Task MarkingInvalidSweepsCapacityForPendingTicketsInSameCategory()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var it = await db.CreatePersonnelAsync(
            "it@example.com",
            "ITPersonnel",
            PersonnelAvailability.Available,
            maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();
        var assigned = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            category: TicketCategory.Hardware,
            assignee: it);
        var pending = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            category: TicketCategory.Hardware,
            needsAssignment: true);

        var result = await db.Workflow.MarkInvalidAsync(assigned.Id, admin.Id, true, "Duplicate spam report", "Admin");
        Assert.True(result.Success, result.Error);

        db.Db.ChangeTracker.Clear();
        var swept = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == pending.Id);
        Assert.Equal(it.Id, swept.AssigneeId);
        Assert.Equal(TicketStatus.Assigned, swept.Status);
        Assert.False(swept.NeedsAssignment);
    }

    [Fact]
    public async Task ConcurrentMarkInvalidCallsOnlyOneSucceeds()
    {
        await using var db = new TestDb(useFileDatabase: true);
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(reporter, location.Room, location.Equipment);

        using var scope1 = db.CreateServiceScope();
        using var scope2 = db.CreateServiceScope();
        var workflow1 = db.CreateWorkflowForScope(scope1);
        var workflow2 = db.CreateWorkflowForScope(scope2);

        var results = await Task.WhenAll(
            workflow1.MarkInvalidAsync(ticket.Id, admin.Id, true, "Duplicate spam", "Admin"),
            workflow2.MarkInvalidAsync(ticket.Id, admin.Id, true, "Duplicate spam", "Admin"));

        Assert.Equal(1, results.Count(result => result.Success));
        var failed = Assert.Single(results, result => !result.Success);
        Assert.False(string.IsNullOrWhiteSpace(failed.Error));

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.InvalidSpam, stored.Status);
        Assert.False(stored.NeedsAssignment);
        Assert.Equal(1, await db.Db.TicketStatusHistories.CountAsync(h =>
            h.TicketId == ticket.Id && h.Status == TicketStatus.InvalidSpam));
        Assert.Equal(1, await db.Db.TicketNotes.CountAsync(n =>
            n.TicketId == ticket.Id && n.Note == "Marked invalid/spam: Duplicate spam"));
        Assert.Equal(1, await db.Db.AuditLogs.CountAsync(a =>
            a.TicketId == ticket.Id && a.Action == "MarkInvalid"));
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
