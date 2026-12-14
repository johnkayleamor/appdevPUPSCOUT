using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class UrgencyTests
{
    [Fact]
    public async Task UrgencyReplacesCategoryAsTheStartingPriority()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var lowLocation = await db.CreateRoomAsync();
        var mediumLocation = await db.CreateRoomAsync();

        var low = await db.Workflow.CreateAsync(NewTicket(lowLocation, "Low"), reporter);
        var medium = await db.Workflow.CreateAsync(NewTicket(mediumLocation, "Medium"), reporter);

        Assert.Equal(TicketPriority.Low, low.Priority);
        Assert.Equal(TicketPriority.Low, low.SuggestedPriority);
        Assert.False(low.NeedsReview);
        Assert.Equal(TicketPriority.Medium, medium.Priority);
        Assert.Equal(TicketPriority.Medium, medium.SuggestedPriority);
        Assert.False(medium.NeedsReview);
    }

    [Fact]
    public async Task HighUrgencyRequiresReasonAndNeedsReview()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var ticket = await db.Workflow.CreateAsync(
            NewTicket(location, "High", "  Safety hazard near the electrical panel.  "),
            reporter);

        Assert.Equal(TicketPriority.High, ticket.Priority);
        Assert.Equal(TicketPriority.High, ticket.SuggestedPriority);
        Assert.Equal("Safety hazard near the electrical panel.", ticket.SuggestedPriorityReason);
        Assert.True(ticket.NeedsReview);
        Assert.False(ticket.PriorityIsManual);
    }

    [Fact]
    public async Task HighUrgencyWithoutReasonIsRejected()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            db.Workflow.CreateAsync(NewTicket(location, "High", "short"), reporter));
    }

    [Fact]
    public void UrgencyParserRejectsCriticalAndNumericValues()
    {
        Assert.False(PriorityService.TryParseUrgency("Critical", out _));
        Assert.False(PriorityService.TryParseUrgency("1", out _));
        Assert.False(PriorityService.TryParseUrgency("", out _));
        Assert.True(PriorityService.TryParseUrgency("high", out var high));
        Assert.Equal(TicketPriority.High, high);
    }

    [Fact]
    public void HighReasonValidationRejectsMarkupAndControlCharacters()
    {
        Assert.True(PriorityService.IsValidUrgencyReason("A valid urgency reason."));
        Assert.False(PriorityService.IsValidUrgencyReason("too short"));
        Assert.False(PriorityService.IsValidUrgencyReason("<b>unsafe</b> reason"));
        Assert.False(PriorityService.IsValidUrgencyReason("unsafe\r\nreason with control"));
        Assert.False(PriorityService.IsValidUrgencyReason(new string('a', 201)));
    }

    [Fact]
    public async Task SafetyHazardRaisesUrgencyButDoesNotNeedReview()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync(isSafetyHazard: true);

        var ticket = await db.Workflow.CreateAsync(NewTicket(location, "Low"), reporter);

        Assert.Equal(TicketPriority.Low, ticket.SuggestedPriority);
        Assert.Equal(TicketPriority.High, ticket.Priority);
        Assert.False(ticket.NeedsReview);
    }

    [Fact]
    public async Task ThreeLowReportsRaiseToMediumWithoutLoweringSuggestedUrgency()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var tickets = new List<Ticket>();
        for (var i = 0; i < 3; i++)
        {
            tickets.Add(await db.Workflow.CreateAsync(NewTicket(location, "Low"), reporter));
        }

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking()
            .Where(t => tickets.Select(ticket => ticket.Id).Contains(t.Id))
            .ToListAsync();

        Assert.All(stored, ticket =>
        {
            Assert.Equal(TicketPriority.Low, ticket.SuggestedPriority);
            Assert.Equal(TicketPriority.Medium, ticket.Priority);
            Assert.False(ticket.NeedsReview);
        });
    }

    [Fact]
    public async Task ReviewClearsNeedsReviewAndAlwaysAuditsEvenWhenUnchanged()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();

        var ticket = await db.Workflow.CreateAsync(
            NewTicket(location, "High", "Class cannot continue because of this."),
            reporter);

        db.Db.ChangeTracker.Clear();
        ticket = await db.Db.Tickets.SingleAsync(t => t.Id == ticket.Id);

        var changed = await db.PriorityService.ChangeManualAsync(
            ticket, TicketPriority.High, "admin-id", "Admin User");

        Assert.True(changed);

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(TicketPriority.High, stored.Priority);
        Assert.True(stored.PriorityIsManual);
        Assert.False(stored.NeedsReview);

        var audit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "ReviewPriority" && log.AdminId == "admin-id");
        Assert.Contains("High -> High", audit.Details, StringComparison.Ordinal);
        Assert.Contains("review by Admin User", audit.Details, StringComparison.Ordinal);
        Assert.Contains("Needs review cleared", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SamePriorityManualChangeIsStillAudited()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var ticket = await db.Workflow.CreateAsync(NewTicket(location, "Low"), reporter);

        var changed = await db.PriorityService.ChangeManualAsync(
            ticket, TicketPriority.Low, "admin-id", "Admin User");

        Assert.True(changed);

        db.Db.ChangeTracker.Clear();
        var audit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "ChangePriority" && log.AdminId == "admin-id");
        Assert.Contains("Low -> Low", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UsersCounterCountsOnlyLoweredHighRequests()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();

        var lowered = await db.Workflow.CreateAsync(
            NewTicket(location, "High", "Class cannot continue because of this."),
            reporter);
        await db.PriorityService.ChangeManualAsync(lowered, TicketPriority.Low, admin.Id, admin.Email);

        var stillHigh = await db.Workflow.CreateAsync(
            NewTicket(location, "High", "Safety concern near the electrical panel."),
            reporter);
        await db.PriorityService.ChangeManualAsync(stillHigh, TicketPriority.High, admin.Id, admin.Email);

        var controller = db.CreateAdminController(admin, "Admin");
        var result = Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(await controller.Users());
        var model = Assert.IsAssignableFrom<List<UserRoleViewModel>>(result.Model);
        var row = model.Single(user => user.UserId == reporter.Id);

        Assert.Equal(1, row.HighRequestsLoweredCount);
    }

    private static TicketCreateViewModel NewTicket(
        LocationSeed location,
        string urgency,
        string? reason = null)
    {
        return new TicketCreateViewModel
        {
            Category = TicketCategory.Facility,
            BuildingId = location.Building.Id,
            FloorId = location.Floor.Id,
            RoomId = location.Room.Id,
            EquipmentId = location.Equipment.Id,
            Description = "A valid ticket description for testing.",
            Urgency = urgency,
            UrgencyReason = reason,
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        };
    }
}
