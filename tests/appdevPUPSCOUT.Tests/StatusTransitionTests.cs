using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class StatusTransitionTests
{
    [Theory]
    [InlineData(TicketStatus.Pending, TicketStatus.Assigned)]
    [InlineData(TicketStatus.Pending, TicketStatus.InvalidSpam)]
    [InlineData(TicketStatus.Assigned, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Assigned, TicketStatus.InvalidSpam)]
    [InlineData(TicketStatus.InProgress, TicketStatus.PendingVerification)]
    [InlineData(TicketStatus.InProgress, TicketStatus.InvalidSpam)]
    [InlineData(TicketStatus.PendingVerification, TicketStatus.Closed)]
    [InlineData(TicketStatus.PendingVerification, TicketStatus.InProgress)]
    [InlineData(TicketStatus.PendingVerification, TicketStatus.InvalidSpam)]
    public void AllowedTransitions_AreAccepted(TicketStatus from, TicketStatus to)
    {
        Assert.True(TicketWorkflowService.IsTransitionAllowed(from, to));
    }

    [Theory]
    [InlineData(TicketStatus.Pending, TicketStatus.InProgress)]
    [InlineData(TicketStatus.Pending, TicketStatus.PendingVerification)]
    [InlineData(TicketStatus.Pending, TicketStatus.Closed)]
    [InlineData(TicketStatus.Assigned, TicketStatus.Pending)]
    [InlineData(TicketStatus.Assigned, TicketStatus.Closed)]
    [InlineData(TicketStatus.InProgress, TicketStatus.Closed)]
    [InlineData(TicketStatus.PendingVerification, TicketStatus.Assigned)]
    [InlineData(TicketStatus.Closed, TicketStatus.InProgress)]
    [InlineData(TicketStatus.InvalidSpam, TicketStatus.Pending)]
    public void DisallowedTransitions_AreRejected(TicketStatus from, TicketStatus to)
    {
        Assert.False(TicketWorkflowService.IsTransitionAllowed(from, to));
    }

    [Fact]
    public async Task ConcurrentStatusChangesOnlyOneSucceeds()
    {
        await using var db = new TestDb(useFileDatabase: true);
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            assignee: staff);

        using var scope1 = db.CreateServiceScope();
        using var scope2 = db.CreateServiceScope();
        var workflow1 = db.CreateWorkflowForScope(scope1);
        var workflow2 = db.CreateWorkflowForScope(scope2);

        var results = await Task.WhenAll(
            workflow1.ChangeStatusAsync(ticket.Id, TicketStatus.PendingVerification, staff.Id, "done"),
            workflow2.ChangeStatusAsync(ticket.Id, TicketStatus.PendingVerification, staff.Id, "done"));

        Assert.Equal(1, results.Count(result => result.Success));
        var failed = Assert.Single(results, result => !result.Success);
        Assert.False(string.IsNullOrWhiteSpace(failed.Error));

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.PendingVerification, stored.Status);
        Assert.NotNull(stored.VerificationStartedAt);
        Assert.Equal(1, await db.Db.TicketStatusHistories.CountAsync(h =>
            h.TicketId == ticket.Id && h.Status == TicketStatus.PendingVerification));
        Assert.Equal(1, await db.Db.AuditLogs.CountAsync(a =>
            a.TicketId == ticket.Id && a.Action == "StatusChange"));
        Assert.Equal(1, await db.Db.TicketNotes.CountAsync(n =>
            n.TicketId == ticket.Id && n.Note == "done"));
    }

    [Fact]
    public async Task StaffCannotCloseTicketThroughChangeStatus()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.PendingVerification,
            assignee: staff);

        var result = await db.Workflow.ChangeStatusAsync(ticket.Id, TicketStatus.Closed, staff.Id, "done");

        Assert.False(result.Success);
        db.Db.ChangeTracker.Clear();
        var updated = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketStatus.PendingVerification, updated.Status);
    }
}
