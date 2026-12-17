using System.Text.Json;
using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace appdevPUPSCOUT.Tests;

public class OtherEquipmentTests
{
    [Fact]
    public async Task ValidOtherEquipmentIsCreatedWithNormalizedKey()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var model = NewTicket(location);
        model.IsOtherEquipment = true;
        model.EquipmentId = 0;
        model.OtherEquipmentName = "Smart   Board";

        var result = await controller.Create(model);

        Assert.IsType<RedirectToActionResult>(result);
        db.Db.ChangeTracker.Clear();
        var ticket = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.ReporterId == reporter.Id);
        Assert.Null(ticket.EquipmentId);
        Assert.Null(ticket.Equipment);
        Assert.Equal("Smart Board", ticket.OtherEquipmentName);
        Assert.Equal("smart board", ticket.OtherEquipmentNameNormalized);
    }

    [Fact]
    public async Task EmptyOtherNameIsRejected()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var model = NewTicket(location);
        model.IsOtherEquipment = true;
        model.EquipmentId = 0;
        model.OtherEquipmentName = "   ";

        var result = await controller.Create(model);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.OtherEquipmentName)));
    }

    [Fact]
    public async Task OtherEquipmentAndRealEquipmentIdCannotBothBeUsed()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var model = NewTicket(location);
        model.IsOtherEquipment = true;
        model.EquipmentId = location.Equipment.Id;
        model.OtherEquipmentName = "Smart Board";

        var result = await controller.Create(model);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.EquipmentId)));
    }

    [Fact]
    public async Task ScriptInOtherNameIsRejected()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var model = NewTicket(location);
        model.IsOtherEquipment = true;
        model.EquipmentId = 0;
        model.OtherEquipmentName = "<script>alert(1)</script>";

        var result = await controller.Create(model);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.OtherEquipmentName)));
    }

    [Fact]
    public async Task OtherNameThatMatchesExistingEquipmentIsRejected()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync("Room A", "Test Equipment");
        var controller = db.CreateTicketsController(reporter, "Student");

        var model = NewTicket(location);
        model.IsOtherEquipment = true;
        model.EquipmentId = 0;
        model.OtherEquipmentName = "  test   EQUIPMENT  ";

        var result = await controller.Create(model);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.OtherEquipmentName)));
        var error = controller.ModelState[nameof(TicketCreateViewModel.OtherEquipmentName)]!.Errors.Single().ErrorMessage;
        Assert.Contains("already exists", error, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Select it from the list", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SimilarReportWarningWorksWithNormalizedOtherName()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        var controller = db.CreateTicketsController(reporter, "Student");

        var result = await controller.GetOpenTickets(location.Room.Id, null, "  smart   BOARD  ");

        var json = Assert.IsType<JsonResult>(result);
        var serialized = JsonSerializer.Serialize(json.Value);
        Assert.Contains(ticket.TrackingNumber, serialized, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PriorityRuleUsesOtherEquipmentKey()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var otherTickets = new List<Ticket>();
        for (var i = 0; i < 3; i++)
        {
            otherTickets.Add(await db.CreateOtherTicketAsync(
                reporter,
                location.Room,
                "Smart Board",
                TicketStatus.Pending,
                TicketPriority.Low,
                category: TicketCategory.Facility));
        }

        var realTicket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low,
            category: TicketCategory.Facility);

        await db.PriorityService.RecheckAsync(location.Room.Id, EquipmentKey.ForOther(" smart   board "));

        db.Db.ChangeTracker.Clear();
        var otherPriorities = await db.Db.Tickets.AsNoTracking()
            .Where(t => otherTickets.Select(ticket => ticket.Id).Contains(t.Id))
            .Select(t => t.Priority)
            .ToListAsync();
        Assert.All(otherPriorities, priority => Assert.Equal(TicketPriority.Medium, priority));

        var realPriority = await db.Db.Tickets.AsNoTracking()
            .Where(t => t.Id == realTicket.Id)
            .Select(t => t.Priority)
            .SingleAsync();
        Assert.Equal(TicketPriority.Low, realPriority);
    }

    [Fact]
    public async Task MostReportedIncludesOtherEquipmentGroups()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync("Room A", "Projector");

        await db.CreateTicketAsync(reporter, location.Room, location.Equipment);
        await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        await db.CreateOtherTicketAsync(reporter, location.Room, "smart   board");

        var controller = db.CreateAdminController(admin, "Admin");
        var result = await controller.MostReported(null, null, null, null, null, null);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<MostReportedViewModel>(view.Model);
        var other = Assert.Single(model.EquipmentCounts, e => e.IsOther);
        Assert.Equal("Smart Board", other.EquipmentName);
        Assert.Equal(2, other.Count);
        Assert.Contains(model.EquipmentCounts, e => !e.IsOther && e.EquipmentName == "Projector" && e.Count == 1);
    }

    [Fact]
    public async Task AdminCanConvertOtherEquipmentAndLinkOpenTickets()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var openTicket = await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        var closedTicket = await db.CreateOtherTicketAsync(
            reporter,
            location.Room,
            "Smart Board",
            TicketStatus.Closed);

        var controller = db.CreateAdminController(admin, "Admin");
        var result = await controller.ConvertOtherEquipment(
            location.Room.Id,
            " Smart   Board ",
            null,
            false);

        Assert.IsType<RedirectToActionResult>(result);

        db.Db.ChangeTracker.Clear();
        var equipment = await db.Db.Equipment.AsNoTracking()
            .SingleAsync(e => e.RoomId == location.Room.Id && e.Name == "Smart Board");

        var linked = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == openTicket.Id);
        Assert.Equal(equipment.Id, linked.EquipmentId);
        Assert.Null(linked.OtherEquipmentName);
        Assert.Null(linked.OtherEquipmentNameNormalized);

        var historical = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == closedTicket.Id);
        Assert.Null(historical.EquipmentId);
        Assert.Equal("smart board", historical.OtherEquipmentNameNormalized);

        var audit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "ConvertOtherEquipment");
        Assert.Contains("Smart Board", audit.Details, StringComparison.Ordinal);
        Assert.Contains("linked 1 open ticket", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NonAdminCannotConvertOtherEquipment()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");

        var controller = db.CreateAdminController(reporter, "Student");
        var result = await controller.ConvertOtherEquipment(location.Room.Id, "Smart Board", null, false);

        Assert.IsType<ForbidResult>(result);
        db.Db.ChangeTracker.Clear();
        Assert.False(await db.Db.Equipment.AnyAsync(e => e.RoomId == location.Room.Id && e.Name == "Smart Board"));
    }

    [Fact]
    public async Task ConvertOtherEquipmentRollsBackEquipmentAndLinksWhenAuditFails()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        await db.Db.Database.ExecuteSqlRawAsync(
            "CREATE TRIGGER FailConvertAudit BEFORE INSERT ON AuditLogs " +
            "BEGIN SELECT RAISE(ABORT, 'forced audit failure'); END;");

        var controller = db.CreateAdminController(admin, "Admin");
        var error = await Assert.ThrowsAnyAsync<Exception>(() =>
            controller.ConvertOtherEquipment(location.Room.Id, "Smart Board", null, false));
        Assert.Contains("forced audit failure", error.ToString(), StringComparison.OrdinalIgnoreCase);

        db.Db.ChangeTracker.Clear();
        Assert.False(await db.Db.Equipment.AnyAsync(e =>
            e.RoomId == location.Room.Id && e.Name == "Smart Board"));
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Null(stored.EquipmentId);
        Assert.Equal("Smart Board", stored.OtherEquipmentName);
        Assert.Equal("smart board", stored.OtherEquipmentNameNormalized);
        Assert.False(await db.Db.AuditLogs.AnyAsync(a => a.Action == "ConvertOtherEquipment"));
    }

    [Fact]
    public async Task ConvertOtherEquipmentConcurrentAdminsCreateOneEquipmentAndAudit()
    {
        await using var db = new TestDb(useFileDatabase: true);
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin1 = await db.CreateUserAsync("admin1@example.com", "Admin");
        var admin2 = await db.CreateUserAsync("admin2@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var first = await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        var second = await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");

        using var scope1 = db.CreateServiceScope();
        using var scope2 = db.CreateServiceScope();
        var controller1 = db.CreateAdminController(admin1, new[] { "Admin" }, null, scope1);
        var controller2 = db.CreateAdminController(admin2, new[] { "Admin" }, null, scope2);

        var results = await Task.WhenAll(
            controller1.ConvertOtherEquipment(location.Room.Id, "Smart Board", null, false),
            controller2.ConvertOtherEquipment(location.Room.Id, "Smart Board", null, false));

        Assert.All(results, result => Assert.IsType<RedirectToActionResult>(result));

        db.Db.ChangeTracker.Clear();
        var roomEquipment = await db.Db.Equipment.AsNoTracking()
            .Where(e => e.RoomId == location.Room.Id)
            .ToListAsync();
        var created = Assert.Single(roomEquipment, e =>
            EquipmentKey.NormalizeOtherName(e.Name) == "smart board");

        var tickets = await db.Db.Tickets.AsNoTracking()
            .Where(t => t.Id == first.Id || t.Id == second.Id)
            .ToListAsync();
        Assert.All(tickets, ticket =>
        {
            Assert.Equal(created.Id, ticket.EquipmentId);
            Assert.Null(ticket.OtherEquipmentName);
            Assert.Null(ticket.OtherEquipmentNameNormalized);
        });

        Assert.Equal(1, await db.Db.AuditLogs.CountAsync(a => a.Action == "ConvertOtherEquipment"));
    }

    [Fact]
    public async Task ConvertOtherEquipmentInvalidatesLookupCacheAfterCommit()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        await db.CreateOtherTicketAsync(reporter, location.Room, "Smart Board");
        var lookup = new LookupCacheService(db.Db, new MemoryCache(new MemoryCacheOptions()));
        Assert.DoesNotContain(lookup.GetEquipment(), e => e.Name == "Smart Board");

        var controller = db.CreateAdminController(admin, new[] { "Admin" }, lookup);
        var result = await controller.ConvertOtherEquipment(location.Room.Id, "Smart Board", null, false);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Contains(lookup.GetEquipment(), e => e.Name == "Smart Board");
    }

    private static TicketCreateViewModel NewTicket(LocationSeed location)
    {
        return new TicketCreateViewModel
        {
            Category = TicketCategory.Facility,
            BuildingId = location.Building.Id,
            FloorId = location.Floor.Id,
            RoomId = location.Room.Id,
            Description = "A valid description for the test.",
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        };
    }
}
