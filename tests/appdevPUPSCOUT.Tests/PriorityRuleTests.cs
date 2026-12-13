using appdevPUPSCOUT.Models;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class PriorityRuleTests
{
    [Fact]
    public async Task ThreeOpenReportsRaisePriorityOneLevel()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var tickets = new List<Ticket>();
        for (var i = 0; i < 3; i++)
        {
            tickets.Add(await db.CreateTicketAsync(
                reporter,
                location.Room,
                location.Equipment,
                TicketStatus.Pending,
                TicketPriority.Low,
                category: TicketCategory.Facility));
        }

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var priorities = await db.Db.Tickets.AsNoTracking()
            .Where(t => tickets.Select(ticket => ticket.Id).Contains(t.Id))
            .Select(t => t.Priority)
            .ToListAsync();

        Assert.All(priorities, priority => Assert.Equal(TicketPriority.Medium, priority));
    }

    [Fact]
    public async Task TwoOpenReportsDoNotRaisePriority()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var first = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var priority = await db.Db.Tickets.AsNoTracking()
            .Where(t => t.Id == first.Id)
            .Select(t => t.Priority)
            .SingleAsync();
        Assert.Equal(TicketPriority.Low, priority);
    }

    [Fact]
    public async Task ManualPriorityIsNeverOverwrittenByTheRule()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var manual = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility,
            priorityIsManual: true);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var manualPriority = await db.Db.Tickets.AsNoTracking()
            .Where(t => t.Id == manual.Id)
            .Select(t => t.Priority)
            .SingleAsync();
        Assert.Equal(TicketPriority.Low, manualPriority);
    }

    [Fact]
    public async Task PriorityNeverRaisesAboveHigh()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var tickets = new List<Ticket>();
        for (var i = 0; i < 3; i++)
        {
            tickets.Add(await db.CreateTicketAsync(
                reporter,
                location.Room,
                location.Equipment,
                TicketStatus.Pending,
                TicketPriority.Medium,
                category: TicketCategory.Hardware));
        }

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var priorities = await db.Db.Tickets.AsNoTracking()
            .Where(t => tickets.Select(ticket => ticket.Id).Contains(t.Id))
            .Select(t => t.Priority)
            .ToListAsync();

        Assert.All(priorities, priority => Assert.Equal(TicketPriority.High, priority));
        Assert.DoesNotContain(TicketPriority.Critical, priorities);
    }

    [Fact]
    public async Task AutomaticAndManualPriorityChangesAreAudited()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        for (var i = 0; i < 3; i++)
        {
            await db.CreateTicketAsync(
                reporter,
                location.Room,
                location.Equipment,
                TicketStatus.Pending,
                TicketPriority.Low,
                category: TicketCategory.Facility);
        }

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var automaticLogs = await db.Db.AuditLogs.AsNoTracking()
            .Where(log => log.Action == "ChangePriority" && log.AdminId == null)
            .ToListAsync();
        Assert.Equal(3, automaticLogs.Count);
        Assert.All(automaticLogs, log =>
        {
            Assert.Contains("Low -> Medium", log.Details, StringComparison.Ordinal);
            Assert.Contains("rule", log.Details, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Rule", log.AdminName);
        });

        var ticket = await db.Db.Tickets.FirstAsync(t => t.RoomId == location.Room.Id);
        var changed = await db.PriorityService.ChangeManualAsync(
            ticket, TicketPriority.High, "admin-id", "Admin User");
        Assert.True(changed);

        db.Db.ChangeTracker.Clear();
        var manualLog = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "ChangePriority" && log.AdminId == "admin-id");
        Assert.Contains("Medium -> High", manualLog.Details, StringComparison.Ordinal);
        Assert.Contains("manual by Admin User", manualLog.Details, StringComparison.Ordinal);
        Assert.Equal("Admin User", manualLog.AdminName);
    }

    [Fact]
    public async Task ClosedAndInvalidTicketsAreNotCounted()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var open = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Closed,
            TicketPriority.Low,
            category: TicketCategory.Facility);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InvalidSpam,
            TicketPriority.Low,
            category: TicketCategory.Facility);

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForEquipment(location.Equipment.Id));

        db.Db.ChangeTracker.Clear();
        var priority = await db.Db.Tickets.AsNoTracking()
            .Where(t => t.Id == open.Id)
            .Select(t => t.Priority)
            .SingleAsync();
        Assert.Equal(TicketPriority.Low, priority);
    }
}
