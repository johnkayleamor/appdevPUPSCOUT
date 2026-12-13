using appdevPUPSCOUT.Controllers;
using appdevPUPSCOUT.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;

namespace appdevPUPSCOUT.Tests;

public class PhotoRemovalTests
{
    [Fact]
    public void CreateViewModel_HasNoFileUploadProperties()
    {
        var fileProperties = typeof(TicketCreateViewModel)
            .GetProperties()
            .Where(p => typeof(IFormFile).IsAssignableFrom(p.PropertyType)
                || typeof(IEnumerable<IFormFile>).IsAssignableFrom(p.PropertyType))
            .Select(p => p.Name)
            .ToList();

        Assert.Empty(fileProperties);
    }

    [Fact]
    public void TicketsController_HasNoPhotoAction()
    {
        var photoAction = typeof(TicketsController).GetMethods()
            .FirstOrDefault(m => string.Equals(m.Name, "Photo", StringComparison.Ordinal));

        Assert.Null(photoAction);
    }

    [Fact]
    public async Task Create_WithPostedFile_CreatesTextOnlyTicket()
    {
        await using var db = new TestDb();
        var reporter = await db.CreateUserAsync("reporter@pup.edu.ph", "Student");
        var location = await db.CreateRoomAsync();
        var controller = db.CreateTicketsController(reporter, "Student");

        var root = Path.Combine(Path.GetTempPath(), "pupscout-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            db.Environment.ContentRootPath = root;

            var file = new FormFile(
                new MemoryStream(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }),
                0,
                4,
                "Photos",
                "photo.jpg");
            var form = new FormCollection(
                new Dictionary<string, StringValues>(),
                new FormFileCollection { file });
            controller.HttpContext.Features.Set<IFormFeature>(new FormFeature(form));

            var result = await controller.Create(NewTicket(location));

            Assert.IsType<RedirectToActionResult>(result);
            db.Db.ChangeTracker.Clear();
            Assert.Equal(1, await db.Db.Tickets.CountAsync(t => t.ReporterId == reporter.Id));
            Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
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
            Description = "A valid description for the test.",
            FormToken = Guid.NewGuid().ToString("N"),
            Source = "List"
        };
    }
}
