using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Tests;

public class TicketLocationValidationTests
{
    [Fact]
    public async Task CreateRejectsEquipmentFromAnotherRoom()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var first = await db.CreateRoomAsync("Room A", "Equipment A");
        var second = await db.CreateRoomAsync("Room B", "Equipment B");
        var controller = db.CreateTicketsController(reporter, "Student");

        var result = await controller.Create(NewTicket(first, second.Equipment.Id));

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.EquipmentId)));
    }

    [Fact]
    public async Task CreateRejectsInactiveRoom()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var location = await db.CreateRoomAsync("Inactive Room", "Equipment A");
        location.Room.IsActive = false;
        await db.Db.SaveChangesAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var result = await controller.Create(NewTicket(location, location.Equipment.Id));

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.True(controller.ModelState.ContainsKey(nameof(TicketCreateViewModel.RoomId)));
    }

    [Fact]
    public async Task SimilarReportRejectsEquipmentFromAnotherRoom()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var first = await db.CreateRoomAsync("Room A", "Equipment A");
        var second = await db.CreateRoomAsync("Room B", "Equipment B");
        var controller = db.CreateTicketsController(reporter, "Student");

        var result = await controller.GetOpenTickets(first.Room.Id, second.Equipment.Id, null);

        Assert.IsType<BadRequestResult>(result);
    }

    [Fact]
    public async Task MapRejectsFloorFromAnotherBuildingAndMissingIds()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var first = await db.CreateRoomAsync("Room A", "Equipment A");
        var second = await db.CreateRoomAsync("Room B", "Equipment B");
        var controller = db.CreateTicketsController(reporter, "Student");

        var wrongFloor = await controller.Map(first.Building.Id, second.Floor.Id);
        var missing = await controller.Map(999999, 999999);

        Assert.IsType<BadRequestResult>(wrongFloor);
        Assert.IsType<BadRequestResult>(missing);
    }

    private static TicketCreateViewModel NewTicket(LocationSeed location, int equipmentId)
    {
        return new TicketCreateViewModel
        {
            Category = TicketCategory.Facility,
            BuildingId = location.Building.Id,
            FloorId = location.Floor.Id,
            RoomId = location.Room.Id,
            EquipmentId = equipmentId,
            Description = "A valid description for the test.",
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        };
    }
}
