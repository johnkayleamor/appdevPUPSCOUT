using appdevPUPSCOUT.Models;
using appdevPUPSCOUT.Services;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class AssignmentTests
{
    [Fact]
    public async Task CreatingATicketAutoAssignsAndNotifiesTheAssigneeAndReporter()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var it = await db.CreatePersonnelAsync("it@example.com", "ITPersonnel");
        await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();

        var ticket = await db.Workflow.CreateAsync(new TicketCreateViewModel
        {
            Category = TicketCategory.Hardware,
            BuildingId = location.Building.Id,
            FloorId = location.Floor.Id,
            RoomId = location.Room.Id,
            EquipmentId = location.Equipment.Id,
            Description = "A valid ticket description for automatic assignment.",
            Urgency = "Medium",
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        }, reporter);

        Assert.Equal(it.Id, ticket.AssigneeId);
        Assert.Equal(TicketStatus.Assigned, ticket.Status);
        Assert.False(ticket.NeedsAssignment);

        var assigneeNotifications = await db.Db.Notifications.AsNoTracking()
            .CountAsync(n => n.UserId == it.Id && n.Message.Contains("assigned to you"));
        var reporterNotifications = await db.Db.Notifications.AsNoTracking()
            .CountAsync(n => n.UserId == reporter.Id && n.Message.Contains("was assigned"));
        Assert.Equal(1, assigneeNotifications);
        Assert.Equal(1, reporterNotifications);
    }

    [Theory]
    [InlineData(TicketCategory.Hardware, "ITPersonnel")]
    [InlineData(TicketCategory.Facility, "MaintenancePersonnel")]
    public async Task AutoAssignmentUsesTheRoleForTheTicketCategory(TicketCategory category, string expectedRole)
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var it = await db.CreatePersonnelAsync("it@example.com", "ITPersonnel");
        var maintenance = await db.CreatePersonnelAsync("maintenance@example.com", "MaintenancePersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: category,
            needsAssignment: true);

        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(ticket.Id));

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(expectedRole == "ITPersonnel" ? it.Id : maintenance.Id, stored.AssigneeId);
        Assert.Equal(TicketStatus.Assigned, stored.Status);
        Assert.False(stored.NeedsAssignment);
    }

    [Fact]
    public async Task OnlyAvailablePersonnelReceiveAutomaticAssignments()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        await db.CreatePersonnelAsync("busy@example.com", "ITPersonnel", PersonnelAvailability.Busy);
        await db.CreatePersonnelAsync("off@example.com", "ITPersonnel", PersonnelAvailability.OffDuty);
        var available = await db.CreatePersonnelAsync("available@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);

        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(ticket.Id));

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(available.Id, stored.AssigneeId);
    }

    [Fact]
    public async Task AssignmentPrefersFewestOpenTicketsAndThenOldestLastAssignment()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var first = await db.CreatePersonnelAsync("first@example.com", "ITPersonnel");
        var second = await db.CreatePersonnelAsync("second@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            status: TicketStatus.Assigned,
            assignee: first,
            category: TicketCategory.Hardware);

        var lighterTicket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(lighterTicket.Id));

        db.Db.ChangeTracker.Clear();
        var assigned = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == lighterTicket.Id);
        Assert.Equal(second.Id, assigned.AssigneeId);

        await db.Db.Users.Where(u => u.Id == first.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.LastAssignedAt, DateTime.UtcNow.AddDays(-2)));
        await db.Db.Users.Where(u => u.Id == second.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.LastAssignedAt, DateTime.UtcNow.AddDays(-1)));

        var tiedTicket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(tiedTicket.Id));

        db.Db.ChangeTracker.Clear();
        var tied = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == tiedTicket.Id);
        Assert.Equal(first.Id, tied.AssigneeId);
    }

    [Fact]
    public async Task CapacityIsEnforcedAndUsesTheDefaultLimitWhenUnset()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var capped = await db.CreatePersonnelAsync("capped@example.com", "ITPersonnel", maxOpenTickets: 1);
        var open = await db.CreatePersonnelAsync("open@example.com", "ITPersonnel", maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            status: TicketStatus.Assigned,
            assignee: capped,
            category: TicketCategory.Hardware);

        var first = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(first.Id));

        db.Db.ChangeTracker.Clear();
        var firstStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == first.Id);
        Assert.Equal(open.Id, firstStored.AssigneeId);

        var second = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.False(await db.Workflow.TryAutoAssignTicketAsync(second.Id));

        db.Db.ChangeTracker.Clear();
        var secondStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == second.Id);
        Assert.Null(secondStored.AssigneeId);
        Assert.True(secondStored.NeedsAssignment);

        var defaultLimit = await db.CreatePersonnelAsync("default@example.com", "ITPersonnel", maxOpenTickets: null);
        for (var i = 0; i < 5; i++)
        {
            await db.CreateTicketAsync(
                reporter,
                location.Room,
                location.Equipment,
                status: TicketStatus.Assigned,
                assignee: defaultLimit,
                category: TicketCategory.Hardware);
        }

        var sixth = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.False(await db.Workflow.TryAutoAssignTicketAsync(sixth.Id));
    }

    [Fact]
    public async Task SuspendedDeactivatedAndReporterAccountsAreSkipped()
    {
        await using var db = new TestDb();
        var reporterIt = await db.CreatePersonnelAsync("reporter-it@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var ownTicket = await db.CreateTicketAsync(
            reporterIt,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.False(await db.Workflow.TryAutoAssignTicketAsync(ownTicket.Id));

        var otherReporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var suspended = await db.CreatePersonnelAsync("suspended@example.com", "ITPersonnel");
        suspended.LockoutEnd = DateTimeOffset.UtcNow.AddDays(1);
        await db.UserManager.UpdateAsync(suspended);

        var deactivated = await db.CreatePersonnelAsync("deactivated@example.com", "ITPersonnel");
        deactivated.IsDeactivated = true;
        await db.UserManager.UpdateAsync(deactivated);

        var active = await db.CreatePersonnelAsync("active@example.com", "ITPersonnel");
        var ticket = await db.CreateTicketAsync(
            otherReporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);
        Assert.True(await db.Workflow.TryAutoAssignTicketAsync(ticket.Id));

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(active.Id, stored.AssigneeId);
    }

    [Fact]
    public async Task NoCandidateFlagsTheTicketAndNotifiesAdminsOnlyOnce()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware);

        Assert.False(await db.Workflow.TryAutoAssignTicketAsync(ticket.Id));
        await db.Workflow.SweepAsync(TicketCategory.Hardware);

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Null(stored.AssigneeId);
        Assert.True(stored.NeedsAssignment);

        var notifications = await db.Db.Notifications.AsNoTracking()
            .Where(n => n.UserId == admin.Id && n.Message.Contains("needs assignment"))
            .CountAsync();
        Assert.Equal(1, notifications);
    }

    [Fact]
    public async Task BecomingAvailableSweepsTheOldestHighPriorityTicketFirst()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var it = await db.CreatePersonnelAsync(
            "it@example.com",
            "ITPersonnel",
            PersonnelAvailability.OffDuty,
            maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();
        var low = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            priority: TicketPriority.Low,
            category: TicketCategory.Hardware,
            needsAssignment: true,
            createdAt: DateTime.UtcNow.AddMinutes(-10));
        var high = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            priority: TicketPriority.High,
            category: TicketCategory.Hardware,
            needsAssignment: true,
            createdAt: DateTime.UtcNow.AddMinutes(-5));

        var result = await db.AvailabilityService.ChangeAsync(
            it.Id,
            PersonnelAvailability.Available,
            null,
            updateMaxOpenTickets: false,
            it.Id,
            it.Email,
            isAdmin: false);

        Assert.True(result.Success);
        db.Db.ChangeTracker.Clear();
        var highStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == high.Id);
        var lowStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == low.Id);
        Assert.Equal(it.Id, highStored.AssigneeId);
        Assert.Null(lowStored.AssigneeId);
        Assert.True(lowStored.NeedsAssignment);
    }

    [Fact]
    public async Task ClosingATicketFreesCapacityAndTriggersASweep()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var it = await db.CreatePersonnelAsync("it@example.com", "ITPersonnel", maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();
        var open = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            status: TicketStatus.PendingVerification,
            assignee: it,
            category: TicketCategory.Hardware);
        var waiting = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);

        var result = await db.Workflow.ConfirmAsync(open.Id, reporter.Id, isAdmin: false, reason: null);

        Assert.True(result.Success);
        db.Db.ChangeTracker.Clear();
        var waitingStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == waiting.Id);
        Assert.Equal(it.Id, waitingStored.AssigneeId);
        Assert.False(waitingStored.NeedsAssignment);
    }

    [Fact]
    public async Task ReassigningATicketFreesCapacityAndTriggersASweep()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var first = await db.CreatePersonnelAsync("first@example.com", "ITPersonnel", maxOpenTickets: 1);
        var second = await db.CreatePersonnelAsync("second@example.com", "ITPersonnel", maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();
        var assigned = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            status: TicketStatus.Assigned,
            assignee: first,
            category: TicketCategory.Hardware);
        var waiting = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);

        var result = await db.Workflow.AssignTicketAsync(
            assigned.Id, second.Id, admin.Id, admin.Email);
        Assert.True(result.Success);

        db.Db.ChangeTracker.Clear();
        var waitingStored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == waiting.Id);
        Assert.Equal(first.Id, waitingStored.AssigneeId);
        Assert.False(waitingStored.NeedsAssignment);
    }

    [Fact]
    public async Task ManualAssignmentValidatesRoleAndRequiresConfirmationForOverride()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var busyIt = await db.CreatePersonnelAsync("busy@example.com", "ITPersonnel", PersonnelAvailability.Busy);
        var maintenance = await db.CreatePersonnelAsync("maintenance@example.com", "MaintenancePersonnel");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware,
            needsAssignment: true);

        var wrongRole = await db.Workflow.AssignTicketAsync(ticket.Id, maintenance.Id, admin.Id, admin.Email);
        Assert.False(wrongRole.Success);
        Assert.Contains("requires ITPersonnel", wrongRole.Error, StringComparison.Ordinal);

        var unconfirmed = await db.Workflow.AssignTicketAsync(ticket.Id, busyIt.Id, admin.Id, admin.Email);
        Assert.False(unconfirmed.Success);
        Assert.Contains("needs confirmation", unconfirmed.Error, StringComparison.OrdinalIgnoreCase);

        var confirmed = await db.Workflow.AssignTicketAsync(
            ticket.Id,
            busyIt.Id,
            admin.Id,
            admin.Email,
            confirmOverride: true);
        Assert.True(confirmed.Success);

        db.Db.ChangeTracker.Clear();
        var stored = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(busyIt.Id, stored.AssigneeId);
        Assert.Equal(TicketStatus.Assigned, stored.Status);
        Assert.False(stored.NeedsAssignment);

        var audit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "Assign" && log.TicketId == ticket.Id);
        Assert.Contains("Confirmed manual override", audit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ManualAssignmentRejectsReporterDeactivatedAndSuspendedAccounts()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var reporterIt = await db.CreatePersonnelAsync("reporter-it@example.com", "ITPersonnel");
        var deactivated = await db.CreatePersonnelAsync("deactivated@example.com", "ITPersonnel");
        deactivated.IsDeactivated = true;
        await db.UserManager.UpdateAsync(deactivated);
        var suspended = await db.CreatePersonnelAsync("suspended@example.com", "ITPersonnel");
        suspended.LockoutEnd = DateTimeOffset.UtcNow.AddDays(1);
        await db.UserManager.UpdateAsync(suspended);
        var location = await db.CreateRoomAsync();

        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware);
        var selfReported = await db.CreateTicketAsync(
            reporterIt,
            location.Room,
            location.Equipment,
            category: TicketCategory.Hardware);

        var reporterAttempt = await db.Workflow.AssignTicketAsync(
            selfReported.Id, reporterIt.Id, admin.Id, admin.Email);
        Assert.False(reporterAttempt.Success);
        Assert.Contains("reporter", reporterAttempt.Error, StringComparison.OrdinalIgnoreCase);

        var deactivatedAttempt = await db.Workflow.AssignTicketAsync(
            ticket.Id, deactivated.Id, admin.Id, admin.Email);
        Assert.False(deactivatedAttempt.Success);
        Assert.Contains("deactivated", deactivatedAttempt.Error, StringComparison.OrdinalIgnoreCase);

        var suspendedAttempt = await db.Workflow.AssignTicketAsync(
            ticket.Id, suspended.Id, admin.Id, admin.Email);
        Assert.False(suspendedAttempt.Success);
        Assert.Contains("suspended", suspendedAttempt.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AvailabilityChangesAreAuthorizedAuditedAndDoNotMoveTickets()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var student = await db.CreateUserAsync("student@example.com", "Student");
        var it = await db.CreatePersonnelAsync("it@example.com", "ITPersonnel");
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var ticket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            status: TicketStatus.Assigned,
            assignee: it,
            category: TicketCategory.Hardware);

        var studentAttempt = await db.AvailabilityService.ChangeAsync(
            it.Id,
            PersonnelAvailability.OffDuty,
            null,
            updateMaxOpenTickets: false,
            student.Id,
            student.Email,
            isAdmin: false);
        Assert.False(studentAttempt.Success);

        var adminChange = await db.AvailabilityService.ChangeAsync(
            it.Id,
            PersonnelAvailability.Busy,
            maxOpenTickets: 3,
            updateMaxOpenTickets: true,
            admin.Id,
            admin.Email,
            isAdmin: true);
        Assert.True(adminChange.Success);

        db.Db.ChangeTracker.Clear();
        var storedUser = await db.Db.Users.AsNoTracking().SingleAsync(u => u.Id == it.Id);
        Assert.Equal(PersonnelAvailability.Busy, storedUser.Availability);
        Assert.Equal(3, storedUser.MaxOpenTickets);

        var storedTicket = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.Id == ticket.Id);
        Assert.Equal(it.Id, storedTicket.AssigneeId);

        var availabilityAudit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "AvailabilityChange" && log.TargetUserId == it.Id);
        Assert.Contains("Available to Busy", availabilityAudit.Details, StringComparison.Ordinal);

        var maxAudit = await db.Db.AuditLogs.AsNoTracking()
            .SingleAsync(log => log.Action == "MaxOpenTicketsChange" && log.TargetUserId == it.Id);
        Assert.Contains("unset to 3", maxAudit.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConcurrentAutomaticAssignmentsDoNotOverloadPersonnel()
    {
        await using var db = new TestDb(useFileDatabase: true);
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        await db.CreatePersonnelAsync("first@example.com", "ITPersonnel", maxOpenTickets: 1);
        await db.CreatePersonnelAsync("second@example.com", "ITPersonnel", maxOpenTickets: 1);
        var location = await db.CreateRoomAsync();

        var ticketIds = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            var ticket = await db.CreateTicketAsync(
                reporter,
                location.Room,
                location.Equipment,
                category: TicketCategory.Hardware,
                needsAssignment: true);
            ticketIds.Add(ticket.Id);
        }

        var scopes = ticketIds.Select(_ => db.CreateServiceScope()).ToList();
        try
        {
            var workflows = scopes.Select(scope => db.CreateWorkflowForScope(scope)).ToList();
            await Task.WhenAll(ticketIds.Select((ticketId, index) =>
                workflows[index].TryAutoAssignTicketAsync(ticketId)));
        }
        finally
        {
            foreach (var scope in scopes)
            {
                scope.Dispose();
            }
        }

        db.Db.ChangeTracker.Clear();
        var tickets = await db.Db.Tickets.AsNoTracking()
            .Where(t => ticketIds.Contains(t.Id))
            .ToListAsync();
        Assert.Equal(2, tickets.Count(t => t.AssigneeId is not null));
        Assert.Equal(2, tickets.Count(t => t.AssigneeId is null && t.NeedsAssignment));

        var openCounts = tickets
            .Where(t => t.AssigneeId is not null)
            .GroupBy(t => t.AssigneeId)
            .Select(group => group.Count())
            .ToList();
        Assert.All(openCounts, count => Assert.Equal(1, count));
    }
}
