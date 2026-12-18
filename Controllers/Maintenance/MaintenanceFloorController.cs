using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "MaintenancePersonnel")]
    public class MaintenanceFloorController(FloorMapService floorMapService) : Controller
    {
        public async Task<IActionResult> MaintenanceFloor()
        {
            ViewBag.FloorMapJson = await floorMapService.BuildJsonAsync(User);
            return View("~/Views/Maintenance/MaintenanceFloor/MaintenanceFloor.cshtml");
        }
    }
}
