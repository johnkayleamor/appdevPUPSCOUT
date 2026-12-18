using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using appdevPUPSCOUT.Services;

namespace appdevPUPSCOUT.Controllers
{
    [Authorize(Roles = "ITPersonnel")]
    public class ITFloorController(FloorMapService floorMapService) : Controller
    {
        public async Task<IActionResult> ITFloor()
        {
            ViewBag.FloorMapJson = await floorMapService.BuildJsonAsync(User);
            return View("~/Views/IT/ITFloor/ITFloor.cshtml");
        }
    }
}
