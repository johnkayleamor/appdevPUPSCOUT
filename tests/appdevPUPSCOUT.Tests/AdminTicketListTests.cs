using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Tests;

public class AdminTicketListTests
{
    [Fact]
    public async Task IncomingTicketsAppearFirstAndTerminalTicketsAppearLast()
    {
        await using var db = new TestDb();
        var admin = await db.CreateUserAsync("admin@pup.edu.ph", "Admin");
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var assignee = await db.CreateUserAsync("it@pup.edu.ph", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var now = DateTime.UtcNow;

        var incoming = await db.CreateTicketAsync(
            reporter, location.Room, location.Equipment,
            status: TicketStatus.Pending, createdAt: now.AddDays(-2));
        var active = await db.CreateTicketAsync(
            reporter, location.Room, location.Equipment,
            status: TicketStatus.Assigned, assignee: assignee, createdAt: now.AddDays(-1));
        var closed = await db.CreateTicketAsync(
            reporter, location.Room, location.Equipment,
            status: TicketStatus.Closed, createdAt: now);
        var invalid = await db.CreateTicketAsync(
            reporter, location.Room, location.Equipment,
            status: TicketStatus.InvalidSpam, createdAt: now.AddHours(1));

        var defaultResult = Assert.IsType<ViewResult>(
            await db.CreateAdminController(admin, "Admin").Tickets(
                status: null, priority: null, category: null, assigneeId: null,
                needsReview: null, needsAssignment: null, from: null, to: null,
                search: null, sort: null, page: 1));
        var defaultTickets = Assert.IsAssignableFrom<List<Ticket>>(defaultResult.Model);
        Assert.Equal(incoming.Id, defaultTickets[0].Id);
        Assert.Equal(active.Id, defaultTickets[1].Id);
        Assert.All(defaultTickets.Skip(2), ticket =>
            Assert.Contains(ticket.Status, new[] { TicketStatus.Closed, TicketStatus.InvalidSpam }));

        var dateResult = Assert.IsType<ViewResult>(
            await db.CreateAdminController(admin, "Admin").Tickets(
                status: null, priority: null, category: null, assigneeId: null,
                needsReview: null, needsAssignment: null, from: null, to: null,
                search: null, sort: "date", page: 1));
        var dateTickets = Assert.IsAssignableFrom<List<Ticket>>(dateResult.Model);
        Assert.Equal(incoming.Id, dateTickets[0].Id);
        Assert.Equal(active.Id, dateTickets[1].Id);
        Assert.All(dateTickets.Skip(2), ticket =>
            Assert.Contains(ticket.Status, new[] { TicketStatus.Closed, TicketStatus.InvalidSpam }));
    }
}
