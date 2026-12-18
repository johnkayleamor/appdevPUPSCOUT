using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Teacher")]
    public class TeacherFloorController(FloorMapService floorMapService) : Controller
    {
        public async Task<IActionResult> TeacherFloor()
        {
            ViewBag.FloorMapJson = await floorMapService.BuildJsonAsync(User);
            return View("~/Views/User/Teacher/TeacherFloor/TeacherFloor.cshtml");
        }
    }
}
