using Microsoft.AspNetCore.Mvc;

namespace appdevPUPSCOUT.Controllers 
{
    public class ITFloorController : Controller
    {
        public IActionResult ITFloor()
        {
            return View("~/Views/IT/ITFloor/ITFloor.cshtml");
        }
    }
}