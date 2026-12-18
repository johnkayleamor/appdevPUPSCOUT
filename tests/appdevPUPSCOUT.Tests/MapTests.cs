using System.Text.Json;
using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Tests;

public class MapTests
{
    [Theory]
    [InlineData("Admin", "Index", "Report")]
    [InlineData("ITPersonnel", "ITReport", "ITReport")]
    [InlineData("MaintenancePersonnel", "MaintenanceReport", "MaintenanceReport")]
    [InlineData("Teacher", "TeacherReport", "TeacherReport")]
    [InlineData("Student", "StudentReport", "StudentReport")]
    public async Task CreateRedirectsToRoleReportFormAndPreservesMapLocation(
        string role,
        string expectedAction,
        string expectedController)
    {
        await using var db = new TestDb();
        var user = await db.CreateUserAsync($"report-{role}@example.com", role);
        var controller = db.CreateTicketsController(user, role);

        var redirect = Assert.IsType<RedirectToActionResult>(
            controller.Create(4, 5, 6, "Map"));

        Assert.Equal(expectedAction, redirect.ActionName);
        Assert.Equal(expectedController, redirect.ControllerName);
        Assert.Equal(4, redirect.RouteValues!["buildingId"]);
        Assert.Equal(5, redirect.RouteValues["floorId"]);
        Assert.Equal(6, redirect.RouteValues["roomId"]);
        Assert.Equal("Map", redirect.RouteValues["source"]);
    }

    [Fact]
    public async Task MapGroupsOpenTicketsAndProvidesSafeViewLink()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var unrelated = await db.CreateUserAsync("unrelated@example.com", "Student");
        var noTicketUser = await db.CreateUserAsync("noticket@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var admin = await db.CreateUserAsync("admin@example.com", "Admin");
        var location = await db.CreateRoomAsync();

        var ownTicket = await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            TicketPriority.High);
        var unrelatedTicket = await db.CreateTicketAsync(
            unrelated,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low);
        var latestOpenTicket = await db.CreateTicketAsync(
            unrelated,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low);

        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Closed,
            TicketPriority.High);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InvalidSpam,
            TicketPriority.High);

        var staffController = db.CreateTicketsController(staff, "ITPersonnel");
        var staffView = Assert.IsType<ViewResult>(await staffController.Map(location.Building.Id, location.Floor.Id));
        var staffJson = (string)staffController.ViewBag.RoomDataJson;
        var staffRoom = GetRoom(staffJson, location.Room.Id);

        Assert.Equal(3, staffRoom.GetProperty("openTicketCount").GetInt32());
        Assert.Equal("Unresolved", staffRoom.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, staffRoom.GetProperty("viewTicketUrl").ValueKind);
        Assert.DoesNotContain("description", staffJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("reporterId", staffJson, StringComparison.OrdinalIgnoreCase);

        var adminController = db.CreateTicketsController(admin, "Admin");
        Assert.IsType<ViewResult>(await adminController.Map(location.Building.Id, location.Floor.Id));
        var adminJson = (string)adminController.ViewBag.RoomDataJson;
        var adminRoom = GetRoom(adminJson, location.Room.Id);
        Assert.Equal($"/Tickets/Details/{latestOpenTicket.Id}", adminRoom.GetProperty("viewTicketUrl").GetString());

        var reporterController = db.CreateTicketsController(reporter, "Student");
        var reporterView = Assert.IsType<ViewResult>(await reporterController.Map(location.Building.Id, location.Floor.Id));
        var reporterJson = (string)reporterController.ViewBag.RoomDataJson;
        var reporterRoom = GetRoom(reporterJson, location.Room.Id);

        Assert.Equal($"/Tickets/Details/{ownTicket.Id}", reporterRoom.GetProperty("viewTicketUrl").GetString());

        var noTicketController = db.CreateTicketsController(noTicketUser, "Student");
        var noTicketView = Assert.IsType<ViewResult>(await noTicketController.Map(location.Building.Id, location.Floor.Id));
        var noTicketJson = (string)noTicketController.ViewBag.RoomDataJson;
        var noTicketRoom = GetRoom(noTicketJson, location.Room.Id);

        Assert.Equal(JsonValueKind.Null, noTicketRoom.GetProperty("viewTicketUrl").ValueKind);
        Assert.Equal(3, noTicketRoom.GetProperty("openTicketCount").GetInt32());
    }

    [Fact]
    public async Task MapShowsInProgressOnlyWhenNoHighPriorityAndSomeWorkInProgress()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var staff = await db.CreateUserAsync("staff@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();

        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.InProgress,
            TicketPriority.Low);
        await db.CreateTicketAsync(
            reporter,
            location.Room,
            location.Equipment,
            TicketStatus.Pending,
            TicketPriority.Low);

        var controller = db.CreateTicketsController(staff, "ITPersonnel");
        Assert.IsType<ViewResult>(await controller.Map(location.Building.Id, location.Floor.Id));

        var room = GetRoom((string)controller.ViewBag.RoomDataJson, location.Room.Id);
        Assert.Equal("In progress", room.GetProperty("status").GetString());
    }

    private static JsonElement GetRoom(string json, int roomId)
    {
        using var document = JsonDocument.Parse(json);
        var rooms = document.RootElement.EnumerateArray().ToList();

        // Clone so the element stays usable after the JsonDocument is disposed.
        return rooms.Single(room => room.GetProperty("id").GetInt32() == roomId).Clone();
    }
}
