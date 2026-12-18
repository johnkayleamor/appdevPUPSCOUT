using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "Student")]
    public class StudentFloorController(FloorMapService floorMapService) : Controller
    {
        public async Task<IActionResult> StudentFloor()
        {
            ViewBag.FloorMapJson = await floorMapService.BuildJsonAsync(User);
            return View("~/Views/User/Student/StudentFloor/StudentFloor.cshtml");
        }
    }
}
