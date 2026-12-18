using appdevPUPSCOUT.Controllers;
using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace appdevPUPSCOUT.Tests;

public class ReportSubmissionTests
{
    [Fact]
    public async Task GetBuildings_ReturnsBuildingOptions()
    {
        await using var db = new TestDb();
        var user = await db.CreateUserAsync("student@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(user, "Student");

        var json = System.Text.Json.JsonSerializer.Serialize(
            Assert.IsType<JsonResult>(controller.GetBuildings()).Value);

        Assert.Contains(location.Building.Id.ToString(), json, StringComparison.Ordinal);
        Assert.Contains(location.Building.Name, json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Student", "StudentReport", "StudentReport")]
    [InlineData("Teacher", "TeacherReport", "TeacherReport")]
    [InlineData("ITPersonnel", "ITReport", "ITReport")]
    [InlineData("MaintenancePersonnel", "MaintenanceReport", "MaintenanceReport")]
    [InlineData("Admin", "Index", "Report")]
    public async Task SubmitReport_ValidSubmissionRedirectsToRoleReportPage(
        string role,
        string expectedAction,
        string expectedController)
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", role);
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, role);

        var result = await controller.SubmitReport(NewTicket(location));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(expectedAction, redirect.ActionName);
        Assert.Equal(expectedController, redirect.ControllerName);
        Assert.Contains("Report submitted. Tracking:", controller.TempData["Message"] as string);

        db.Db.ChangeTracker.Clear();
        var ticket = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.ReporterId == reporter.Id);
        Assert.Equal(location.Room.Id, ticket.RoomId);
        Assert.Equal(location.Equipment.Id, ticket.EquipmentId);
    }

    [Fact]
    public async Task SubmitReport_InvalidModelRedirectsBackWithErrorAndCreatesNoTicket()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");
        var model = NewTicket(location);
        model.EquipmentId = null;

        var result = await controller.SubmitReport(model);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("StudentReport", redirect.ActionName);
        Assert.Equal("StudentReport", redirect.ControllerName);
        Assert.Contains("Select equipment", controller.TempData["Error"] as string, StringComparison.Ordinal);
        Assert.Null(controller.TempData["Message"]);
        Assert.Equal(0, await db.Db.Tickets.CountAsync(t => t.ReporterId == reporter.Id));
    }

    [Fact]
    public async Task SubmitReport_HighUrgencyWithoutReasonIsRejected()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "Teacher");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Teacher");
        var model = NewTicket(location);
        model.Urgency = "High";

        var result = await controller.SubmitReport(model);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("TeacherReport", redirect.ActionName);
        Assert.False(string.IsNullOrWhiteSpace(controller.TempData["Error"] as string));
        Assert.Equal(0, await db.Db.Tickets.CountAsync(t => t.ReporterId == reporter.Id));
    }

    [Fact]
    public async Task SubmitReport_WithOtherEquipmentCreatesTicketWithNormalizedName()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@example.com", "ITPersonnel");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "ITPersonnel");
        var model = NewTicket(location);
        model.EquipmentId = null;
        model.IsOtherEquipment = true;
        model.OtherEquipmentName = "Smart   Board";

        var result = await controller.SubmitReport(model);

        Assert.IsType<RedirectToActionResult>(result);
        db.Db.ChangeTracker.Clear();
        var ticket = await db.Db.Tickets.AsNoTracking().SingleAsync(t => t.ReporterId == reporter.Id);
        Assert.Null(ticket.EquipmentId);
        Assert.Equal("Smart Board", ticket.OtherEquipmentName);
        Assert.Equal("smart board", ticket.OtherEquipmentNameNormalized);
    }

    [Fact]
    public void ReportPages_RequireTheirMatchingRole()
    {
        var expected = new (Type Controller, string Role)[]
        {
            (typeof(ReportController), "Admin"),
            (typeof(ITReportController), "ITPersonnel"),
            (typeof(MaintenanceReportController), "MaintenancePersonnel"),
            (typeof(StudentReportController), "Student"),
            (typeof(TeacherReportController), "Teacher")
        };

        foreach (var (controllerType, role) in expected)
        {
            var attribute = Assert.Single(
                controllerType.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
                    .Cast<AuthorizeAttribute>());
            Assert.Equal(role, attribute.Roles);
        }
    }

    private static TicketCreateViewModel NewTicket(LocationSeed location)
    {
        return new TicketCreateViewModel
        {
            Category = TicketCategory.Facility,
            BuildingId = location.Building.Id,
            FloorId = location.Floor.Id,
            RoomId = location.Room.Id,
            EquipmentId = location.Equipment.Id,
            Description = "A valid description for the report submission test.",
            Urgency = "Medium",
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        };
    }
}
